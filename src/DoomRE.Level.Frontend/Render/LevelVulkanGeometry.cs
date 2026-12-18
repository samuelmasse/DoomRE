namespace DoomRE;

/// <summary>Builds and uploads static level-owned Vulkan wall, flat, sky-mask, and masked-midtexture vertex buffers.</summary>
[Level]
public unsafe class LevelVulkanGeometry(
    VulkanFrameContext frameContext,
    LevelVk vk,
    LevelMap map,
    LevelSubsectorTriangulator triangulator)
{
    private GeometryState state;

    /// <summary>Gets whether static level geometry has been uploaded to the GPU.</summary>
    public bool IsLoaded => state.Loaded;
    /// <summary>Gets the GPU vertex buffer holding opaque walls, floors, ceilings, skies, and sky-hack masks.</summary>
    public VulkanBuffer OpaqueBuffer => state.OpaqueBuffer;
    /// <summary>Gets the vertex count in <see cref="OpaqueBuffer"/>.</summary>
    public int OpaqueVertexCount => state.OpaqueCount;
    /// <summary>Gets the GPU vertex buffer holding double-sided masked midtexture quads.</summary>
    public VulkanBuffer MaskedBuffer => state.MaskedBuffer;
    /// <summary>Gets the vertex count in <see cref="MaskedBuffer"/>.</summary>
    public int MaskedVertexCount => state.MaskedCount;

    /// <summary>Triangulates subsectors, emits all static wall quads, and uploads both buffers into <see cref="LevelVk"/>.</summary>
    public void Build()
    {
        if (state.Loaded)
            return;

        var opaque = new List<GpuWorldVertex>(map.Linedefs.Length * 18 + map.Subsectors.Length * 12);
        var masked = new List<GpuWorldVertex>(map.Linedefs.Length * 4);
        var selfRef = triangulator.DetectSelfReferencingSectors();

        triangulator.BuildFlats(opaque);
        BuildAllWalls(selfRef, opaque, masked);

        state.OpaqueCount = opaque.Count;
        state.MaskedCount = masked.Count;
        state.OpaqueBuffer = UploadVertexBuffer(opaque);
        state.MaskedBuffer = UploadVertexBuffer(masked);
        state.Loaded = true;
    }

    private void BuildAllWalls(bool[] selfRef, List<GpuWorldVertex> opaque, List<GpuWorldVertex> masked)
    {
        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref readonly var line = ref map.Linedefs[i];
            var v1Raw = map.Vertexes[line.Geo.V1];
            var v2Raw = map.Vertexes[line.Geo.V2];
            var p1 = new Vec2(v1Raw.X / (float)Fixed16.FracUnit, v1Raw.Y / (float)Fixed16.FracUnit);
            var p2 = new Vec2(v2Raw.X / (float)Fixed16.FracUnit, v2Raw.Y / (float)Fixed16.FracUnit);
            var segLen = Vec2.Distance(p1, p2);

            if (segLen < 0.001f)
                continue;

            var contrast = v1Raw.Y == v2Raw.Y
                ? GpuWorldVertex.ContrastDarker
                : (v1Raw.X == v2Raw.X ? GpuWorldVertex.ContrastBrighter : 0u);
            var pegFlags = ((line.Flags & DoomLineFlags.DontPegTop) != 0 ? GpuWorldVertex.FlagDontPegTop : 0u)
                | ((line.Flags & DoomLineFlags.DontPegBottom) != 0 ? GpuWorldVertex.FlagDontPegBottom : 0u);
            var baseFlags = contrast | pegFlags;

            if (line.Sides.RightSidedef >= 0)
                EmitSide(p1, p2, segLen, line.Sides.RightSidedef, line.Sides.FrontSector, line.Sides.BackSector, baseFlags, selfRef, opaque, masked);

            if (line.Sides.LeftSidedef >= 0 && (line.Flags & DoomLineFlags.TwoSided) != 0)
                EmitSide(p2, p1, segLen, line.Sides.LeftSidedef, line.Sides.BackSector, line.Sides.FrontSector, baseFlags, selfRef, opaque, masked);
        }
    }

    private void EmitSide(
        Vec2 start,
        Vec2 end,
        float length,
        int sidedefIdx,
        int frontSector,
        int backSector,
        uint baseFlags,
        bool[] selfRef,
        List<GpuWorldVertex> opaque,
        List<GpuWorldVertex> masked)
    {
        if (frontSector < 0)
            return;

        ref readonly var side = ref map.Sidedefs[sidedefIdx];
        var yOfs = side.TextureOffset.Y / (float)Fixed16.FracUnit;

        if (backSector < 0)
        {
            EmitQuad(opaque, start, end, length, yOfs, (frontSector, -1), (uint)sidedefIdx, GpuWorldVertex.KindMid1Sided | baseFlags);
            return;
        }

        if (frontSector != backSector && !selfRef[frontSector] && !selfRef[backSector])
        {
            var secs = new Vec2i(frontSector, backSector);
            EmitQuad(opaque, start, end, length, yOfs, secs, (uint)sidedefIdx, GpuWorldVertex.KindUpper | baseFlags);
            EmitQuad(opaque, start, end, length, yOfs, secs, (uint)sidedefIdx, GpuWorldVertex.KindLower | baseFlags);
            EmitQuad(opaque, start, end, length, yOfs, secs, (uint)sidedefIdx, GpuWorldVertex.KindSkyMask | baseFlags);
        }

        if (side.MidTexture != 0)
            EmitQuad(masked, start, end, length, yOfs, (frontSector, backSector), (uint)sidedefIdx, GpuWorldVertex.KindMaskedMid | baseFlags);
    }

    private static void EmitQuad(
        List<GpuWorldVertex> target,
        Vec2 p1,
        Vec2 p2,
        float length,
        float yOfs,
        Vec2i sectors,
        uint sidedefIdx,
        uint bottomKind)
    {
        var topKind = bottomKind | GpuWorldVertex.FlagTopVertex;
        var bl = new GpuWorldVertex(p1, (0f, yOfs), sectors, (sidedefIdx, bottomKind));
        var br = new GpuWorldVertex(p2, (length, yOfs), sectors, (sidedefIdx, bottomKind));
        var tr = new GpuWorldVertex(p2, (length, yOfs), sectors, (sidedefIdx, topKind));
        var tl = new GpuWorldVertex(p1, (0f, yOfs), sectors, (sidedefIdx, topKind));

        target.Add(bl);
        target.Add(br);
        target.Add(tr);
        target.Add(bl);
        target.Add(tr);
        target.Add(tl);
    }

    private VulkanBuffer UploadVertexBuffer(List<GpuWorldVertex> vertices)
    {
        if (vertices.Count == 0)
            return default;

        var span = CollectionsMarshal.AsSpan(vertices);
        var bytes = MemoryMarshal.AsBytes(span);
        var size = (ulong)bytes.Length;
        var staging = vk.CreateBuffer(size, VkBufferUsageFlags.TransferSrc, VulkanMemoryUsage.CpuToGpu);
        bytes.CopyTo(new Span<byte>((void*)staging.MappedPointer, bytes.Length));

        var gpuBuffer = vk.CreateBuffer(size, VkBufferUsageFlags.VertexBuffer | VkBufferUsageFlags.TransferDst, VulkanMemoryUsage.GpuOnly);
        var api = vk.Vk;
        var src = staging.Buffer;
        var dst = gpuBuffer.Buffer;

        frameContext.ImmediateSubmitter.Submit(cmd =>
        {
            var copy = new VkBufferCopy { SrcOffset = 0, DstOffset = 0, Size = size };
            api.CmdCopyBuffer(cmd, src, dst, 1, &copy);
        });

        vk.Retire(staging);
        return gpuBuffer;
    }

    private struct GeometryState
    {
        public VulkanBuffer OpaqueBuffer;
        public VulkanBuffer MaskedBuffer;
        public int OpaqueCount;
        public int MaskedCount;
        public bool Loaded;
    }
}

namespace DoomRE;

/// <summary>Builds and uploads interpolated 3D sprite billboards and Spectre fuzz quads for <see cref="LevelVulkanRenderer"/>.</summary>
[Level]
public unsafe class LevelVulkanSprites(
    LevelVk vk,
    AppWadContent wadContent,
    AppVulkanAssets assets,
    AppModern2DRenderer modern2D,
    LevelMap map,
    LevelMobjBag mobjs,
    LevelRenderSnapshot snapshot)
{
    private const float MaxFloorLift = 14f;
    private const float NearFloorMargin = 4f;
    private const int InitialCapacity = 2048;

    private readonly VulkanBuffer[] opaqueBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly VulkanBuffer[] fuzzBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly int[] opaqueCaps = new int[VulkanGraphicsSession.FramesInFlight];
    private readonly int[] fuzzCaps = new int[VulkanGraphicsSession.FramesInFlight];
    private GpuSpriteVertex[] opaqueCpu = new GpuSpriteVertex[InitialCapacity];
    private GpuSpriteVertex[] fuzzCpu = new GpuSpriteVertex[512];
    private int opaqueCount;
    private int fuzzCount;

    /// <summary>Gets the number of uploaded non-fuzz 3D sprite vertices for the active frame.</summary>
    public int OpaqueVertexCount => opaqueCount;
    /// <summary>Gets the number of uploaded Spectre/invisibility fuzz vertices for the active frame.</summary>
    public int FuzzVertexCount => fuzzCount;

    /// <summary>Gets the opaque sprite vertex buffer for frame slot <paramref name="slot"/>.</summary>
    public VkBuffer GetOpaqueBuffer(int slot) => opaqueBuffers[slot].Buffer;

    /// <summary>Gets the fuzz sprite vertex buffer for frame slot <paramref name="slot"/>.</summary>
    public VkBuffer GetFuzzBuffer(int slot) => fuzzBuffers[slot].Buffer;

    /// <summary>Collects all visible 3D sprites and optional invisible weapon psprites, then uploads GPU buffers.</summary>
    public void BuildAndUpload(
        int slot,
        int viewerSlot,
        int playerIndex,
        Vec3 camEye,
        float camAngleRad,
        float interpAlpha,
        WorldPlayerSession player,
        Box2 vpRect,
        Vec2 weaponScale)
    {
        opaqueCount = 0;
        fuzzCount = 0;

        if (!assets.IsReady)
            return;

        var right = new Vec2(MathF.Sin(camAngleRad), -MathF.Cos(camAngleRad));
        var forward = new Vec2(MathF.Cos(camAngleRad), MathF.Sin(camAngleRad));

        foreach (var mo in mobjs.Ents)
        {
            if (mo.Slot == viewerSlot)
                continue;

            EmitMobjSprite(mo, camEye, right, forward, interpAlpha);
        }

        var invis = player.Powers[(int)DoomPowerType.Invisibility];

        if (invis > 4 * 32 || (invis & 8) != 0)
            EmitFuzzPsprites(player, playerIndex, interpAlpha, vpRect, weaponScale);

        UploadBuffer(opaqueBuffers, opaqueCaps, slot, opaqueCpu.AsSpan(0, opaqueCount));
        UploadBuffer(fuzzBuffers, fuzzCaps, slot, fuzzCpu.AsSpan(0, fuzzCount));
    }

    /// <summary>Queues visible native-resolution player weapon psprites into <see cref="AppModern2DRenderer"/>.</summary>
    public void QueueWeaponPsprites(
        WorldPlayerSession player,
        int playerIndex,
        LevelSector sector,
        float interpAlpha,
        Box2 vpRect,
        Vec2 weaponScale)
    {
        var invis = player.Powers[(int)DoomPowerType.Invisibility];

        if (invis > 4 * 32 || (invis & 8) != 0)
            return;

        var lightBand = Math.Clamp((sector.Metrics.LightLevel >> BspViewContext.LightSegShift) + player.Data.View.ExtraLight, 0, 15);
        var normalCmap = Math.Clamp((15 - lightBand) * 4 - 23, 0, 31);
        var center = (vpRect.Min + vpRect.Max) * 0.5f;

        for (var i = 0; i < WorldPlayerSession.PspriteCount; i++)
        {
            var psp = player.Psprites[i];

            if (psp.State == DoomStateId.S_NULL)
                continue;

            var st = DoomInfoCatalog.GetState(psp.State);
            var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(st.Sprite));
            var frameIdx = st.Frame & DoomStateDef.FrameMask;

            if (def == null || (uint)frameIdx >= (uint)def.FrameCount)
                continue;

            var frame = def.GetFrame(frameIdx);
            var patchIdx = frame.GetPatch(0);

            if (patchIdx < 0)
                continue;

            var patch = wadContent.Sprites.GetPatch(patchIdx);
            var offset = snapshot.LerpPspriteOffset(playerIndex, i, interpAlpha);
            var fullBright = (st.Frame & DoomStateDef.FullBrightFlag) != 0;
            var cmap = player.Data.View.FixedColormap != 0 ? player.Data.View.FixedColormap : (fullBright ? 0 : normalCmap);
            var texId = assets.SpriteBaseId + (uint)patchIdx;
            modern2D.DrawPatchDirect(patch, texId, (offset.X - 160f, offset.Y - 100f), center, weaponScale, cmap, 0, frame.IsFlipped(0));
        }
    }

    private void EmitMobjSprite(EntMutIdx mo, Vec3 camEye, Vec2 right, Vec2 forward, float alpha)
    {
        var (pos, angle) = snapshot.LerpMobj(mo, alpha);
        var dx = pos.X - camEye.X;
        var dy = pos.Y - camEye.Y;
        var depth = dx * forward.X + dy * forward.Y;

        if (depth < 2f)
            return;

        if (!TryResolveSprite(mo.Sprite, mo.Frame, (dx, dy), angle, out var patchIdx, out var flip))
            return;

        var patch = wadContent.Sprites.GetPatch(patchIdx);
        var texId = assets.SpriteBaseId + (uint)patchIdx;
        var sector = map.Sectors[Math.Clamp(mo.Sector, 0, map.Sectors.Length - 1)];
        var floorZ = snapshot.LerpFloorZ(sector.Index, alpha);
        var topZ = pos.Z + patch.Offset.Y;
        var botZ = topZ - patch.Height;

        if (botZ < floorZ && pos.Z <= floorZ + NearFloorMargin)
        {
            var overhang = floorZ - botZ;

            if (overhang <= MaxFloorLift)
            {
                topZ += overhang;
                botZ += overhang;
            }
        }

        var leftDist = -patch.Offset.X;
        var rightDist = patch.Width - patch.Offset.X;
        var bl = new Vec3(pos.X + right.X * leftDist, pos.Y + right.Y * leftDist, botZ);
        var br = new Vec3(pos.X + right.X * rightDist, pos.Y + right.Y * rightDist, botZ);
        var tr = new Vec3(pos.X + right.X * rightDist, pos.Y + right.Y * rightDist, topZ);
        var tl = new Vec3(pos.X + right.X * leftDist, pos.Y + right.Y * leftDist, topZ);

        var u0 = flip ? patch.Width : 0f;
        var u1 = flip ? 0f : patch.Width;
        var flags = PackSpriteFlags(sector.Metrics.LightLevel, mo.Frame, mo.Flags);

        if ((mo.Flags & DoomMobjFlags.Shadow) != 0)
            AddQuad(ref fuzzCpu, ref fuzzCount, bl, br, tr, tl, u0, u1, patch.Height, texId, flags);
        else AddQuad(ref opaqueCpu, ref opaqueCount, bl, br, tr, tl, u0, u1, patch.Height, texId, flags);
    }

    private void EmitFuzzPsprites(WorldPlayerSession player, int playerIndex, float alpha, Box2 vpRect, Vec2 weaponScale)
    {
        var center = (vpRect.Min + vpRect.Max) * 0.5f;

        for (var i = 0; i < WorldPlayerSession.PspriteCount; i++)
        {
            var psp = player.Psprites[i];

            if (psp.State == DoomStateId.S_NULL)
                continue;

            var st = DoomInfoCatalog.GetState(psp.State);
            var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(st.Sprite));
            var frameIdx = st.Frame & DoomStateDef.FrameMask;

            if (def == null || (uint)frameIdx >= (uint)def.FrameCount)
                continue;

            var frame = def.GetFrame(frameIdx);
            var patchIdx = frame.GetPatch(0);

            if (patchIdx < 0)
                continue;

            var patch = wadContent.Sprites.GetPatch(patchIdx);
            var offset = snapshot.LerpPspriteOffset(playerIndex, i, alpha);
            var x0 = center.X + (offset.X - 160f - patch.Offset.X) * weaponScale.X;
            var y0 = center.Y + (offset.Y - patch.Offset.Y - 100f) * weaponScale.Y;
            var x1 = x0 + patch.Width * weaponScale.X;
            var y1 = y0 + patch.Height * weaponScale.Y;
            var invW = 2f / MathF.Max(1f, vpRect.Size.X);
            var invH = 2f / MathF.Max(1f, vpRect.Size.Y);
            var nx0 = (x0 - vpRect.Min.X) * invW - 1f;
            var nx1 = (x1 - vpRect.Min.X) * invW - 1f;
            var ny0 = 1f - (y0 - vpRect.Min.Y) * invH;
            var ny1 = 1f - (y1 - vpRect.Min.Y) * invH;
            var flip = frame.IsFlipped(0);
            var u0 = flip ? patch.Width : 0f;
            var u1 = flip ? 0f : patch.Width;
            var texId = assets.SpriteBaseId + (uint)patchIdx;
            var flags = GpuSpriteVertex.FlagScreenSpace;

            AddQuad(
                ref fuzzCpu,
                ref fuzzCount,
                (nx0, ny1, 0f),
                (nx1, ny1, 0f),
                (nx1, ny0, 0f),
                (nx0, ny0, 0f),
                u0,
                u1,
                patch.Height,
                texId,
                flags);
        }
    }

    private bool TryResolveSprite(
        DoomSpriteId spriteId,
        int stateFrame,
        Vec2 deltaFromCam,
        uint mobjAngle,
        out int patchIdx,
        out bool flip)
    {
        patchIdx = -1;
        flip = false;
        var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(spriteId));
        var frameIdx = stateFrame & DoomStateDef.FrameMask;

        if (def == null || (uint)frameIdx >= (uint)def.FrameCount)
            return false;

        var frame = def.GetFrame(frameIdx);
        var rot = 0;

        if (frame.HasRotations)
        {
            var angleToSprite = (uint)(long)(MathF.Atan2(deltaFromCam.Y, deltaFromCam.X) * (4294967296.0 / (2.0 * Math.PI)));
            rot = (int)((angleToSprite - mobjAngle + (BamAngle.Ang45 / 2u) * 9u) >> 29);
        }

        patchIdx = frame.GetPatch(rot);
        flip = frame.IsFlipped(rot);
        return patchIdx >= 0;
    }

    private static uint PackSpriteFlags(int lightLevel, int stateFrame, DoomMobjFlags mobjFlags)
    {
        var flags = (uint)Math.Clamp(lightLevel, 0, 255);

        if ((stateFrame & DoomStateDef.FullBrightFlag) != 0)
            flags |= GpuSpriteVertex.FlagFullBright;

        var trans = ((uint)(mobjFlags & DoomMobjFlags.TranslationMask)) >> 26;
        flags |= (trans & 3u) << GpuSpriteVertex.TranslationShift;
        return flags;
    }

    private static void AddQuad(
        ref GpuSpriteVertex[] cpu,
        ref int count,
        Vec3 bl,
        Vec3 br,
        Vec3 tr,
        Vec3 tl,
        float u0,
        float u1,
        float h,
        uint texId,
        uint flags)
    {
        if (count + 6 > cpu.Length)
        {
            var grown = new GpuSpriteVertex[BitOperations.RoundUpToPowerOf2((uint)(count + 6))];
            cpu.AsSpan(0, count).CopyTo(grown);
            cpu = grown;
        }

        cpu[count++] = new(bl, (u0, h), texId, flags);
        cpu[count++] = new(br, (u1, h), texId, flags);
        cpu[count++] = new(tr, (u1, 0f), texId, flags);
        cpu[count++] = new(bl, (u0, h), texId, flags);
        cpu[count++] = new(tr, (u1, 0f), texId, flags);
        cpu[count++] = new(tl, (u0, 0f), texId, flags);
    }

    private void UploadBuffer(VulkanBuffer[] buffers, int[] caps, int slot, ReadOnlySpan<GpuSpriteVertex> data)
    {
        if (data.Length == 0)
            return;

        if (caps[slot] < data.Length)
        {
            if (!buffers[slot].Buffer.IsNull)
                vk.Retire(buffers[slot]);

            var nextCap = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(data.Length, 512));
            buffers[slot] = vk.CreateBuffer(
                (ulong)(nextCap * sizeof(GpuSpriteVertex)),
                VkBufferUsageFlags.VertexBuffer,
                VulkanMemoryUsage.CpuToGpu);
            caps[slot] = nextCap;
        }

        var bytes = MemoryMarshal.AsBytes(data);
        bytes.CopyTo(new Span<byte>((void*)buffers[slot].MappedPointer, bytes.Length));
    }
}

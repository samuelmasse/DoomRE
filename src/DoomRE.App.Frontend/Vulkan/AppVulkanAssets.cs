namespace DoomRE;

/// <summary>Owns the shared GPU storage buffers and Set 0 descriptor for all indexed WAD art, COLORMAP, and PLAYPAL.</summary>
[App]
public unsafe class AppVulkanAssets(
    VulkanFrameContext frameContext,
    AppVk vk,
    AppWadContent wadContent,
    AppPatchCache patchCache,
    AppRemasterAssets remaster,
    AppVulkanAssetPacker packer)
{
    private readonly uint[] fontPatchIds = new uint[AppPatchCache.FontSize];
    private AssetState state;

    /// <summary>Gets whether the Set 0 descriptor layout and buffers are initialized.</summary>
    public bool IsInitialized => !state.SetLayout.IsNull;
    /// <summary>Gets whether active WAD assets have been uploaded to the GPU.</summary>
    public bool IsReady => state.Ready;
    /// <summary>Gets the shared Set 0 descriptor set layout.</summary>
    public VkDescriptorSetLayout SetLayout => state.SetLayout;
    /// <summary>Gets the shared Set 0 descriptor set bound by all modern indexed shaders.</summary>
    public VkDescriptorSet DescriptorSet => state.DescriptorSet;
    /// <summary>Gets the starting GPU texture index for 64x64 flats.</summary>
    public uint FlatBaseId => state.FlatBaseId;
    /// <summary>Gets the starting GPU texture index for decoded sprite patches.</summary>
    public uint SpriteBaseId => state.SpriteBaseId;
    /// <summary>Gets a monotonic version incremented each time WAD GPU assets are reloaded.</summary>
    public int Version => state.Version;

    /// <summary>Creates the shared Set 0 descriptor set and placeholder buffers once at startup.</summary>
    public void Load()
    {
        if (IsInitialized)
            return;

        state.SetLayout = CreateAssetsSetLayout();
        var poolSize = new VkDescriptorPoolSize { Type = VkDescriptorType.StorageBuffer, DescriptorCount = 8 };
        var poolInfo = new VkDescriptorPoolCreateInfo { MaxSets = 2, PoolSizeCount = 1, PPoolSizes = &poolSize };
        state.DescriptorPool = vk.CreateDescriptorPool(in poolInfo);
        state.DescriptorSet = AllocateSet(state.DescriptorPool, state.SetLayout);
        state.PatchIds = [];
        fontPatchIds.AsSpan().Fill(Gpu2DVertex.SolidTexId);

        UploadEmptyBuffers();
    }

    /// <summary>Packs and uploads all textures, flats, sprites, UI patches, COLORMAP, and PLAYPAL from the active WAD.</summary>
    public void Reload()
    {
        if (!IsInitialized)
            Load();

        if (!wadContent.IsLoaded)
        {
            state.Ready = false;
            return;
        }

        var packed = packer.Pack();
        RetireBuffers();
        state.TexelBuffer = UploadGpuBuffer<uint>(packed.TexelWords);
        state.TexInfoBuffer = UploadGpuBuffer<GpuTexInfo>(packed.TexInfos);
        state.ColormapBuffer = UploadGpuBuffer<uint>(packed.ColormapWords);
        state.PaletteBuffer = UploadGpuBuffer<uint>(packed.PaletteWords);
        state.FlatBaseId = packed.FlatBaseId;
        state.SpriteBaseId = packed.SpriteBaseId;
        state.PatchIds = packed.PatchIds;
        CacheFontPatchIds();
        WriteDescriptorSet();
        state.Ready = true;
        state.Version++;
    }

    /// <summary>Looks up a packed UI or HUD patch by lump name.</summary>
    public bool TryGetPatchId(string name, out uint texId, out WadPatch patch)
    {
        if (state.Ready && !string.IsNullOrEmpty(name) && state.PatchIds.TryGetValue(name, out texId))
        {
            var found = remaster.TryGetWidescreenPatch(name) ?? patchCache.TryGet(name);

            if (found != null)
            {
                patch = found;
                return true;
            }
        }

        texId = 0;
        patch = null!;
        return false;
    }

    /// <summary>Looks up a packed <c>STCFN</c> bitmap font glyph by ASCII character.</summary>
    public bool TryGetFontGlyph(char ch, out uint texId, out WadPatch patch)
    {
        var upper = char.ToUpperInvariant(ch);

        if (state.Ready && upper >= AppPatchCache.FontStartChar && upper <= AppPatchCache.FontEndChar)
        {
            var id = fontPatchIds[upper - AppPatchCache.FontStartChar];
            var found = patchCache.GetFontGlyph(upper);

            if (id != Gpu2DVertex.SolidTexId && found != null)
            {
                texId = id;
                patch = found;
                return true;
            }
        }

        texId = 0;
        patch = null!;
        return false;
    }

    private void CacheFontPatchIds()
    {
        fontPatchIds.AsSpan().Fill(Gpu2DVertex.SolidTexId);

        for (var i = 0; i < AppPatchCache.FontSize; i++)
        {
            var code = AppPatchCache.FontStartChar + i;

            if (state.PatchIds.TryGetValue($"STCFN{code:000}", out var id))
                fontPatchIds[i] = id;
        }
    }

    private void UploadEmptyBuffers()
    {
        ReadOnlySpan<uint> dummy = [0u, 0u, 0u, 0u];
        ReadOnlySpan<GpuTexInfo> dummyInfo = [new(0u, 1u, 1u, 0u)];
        state.TexelBuffer = UploadGpuBuffer(dummy);
        state.TexInfoBuffer = UploadGpuBuffer(dummyInfo);
        state.ColormapBuffer = UploadGpuBuffer(dummy);
        state.PaletteBuffer = UploadGpuBuffer(dummy);
        WriteDescriptorSet();
    }

    private VulkanBuffer UploadGpuBuffer<T>(ReadOnlySpan<T> items) where T : unmanaged
    {
        var bytes = MemoryMarshal.AsBytes(items);
        var size = (ulong)Math.Max(16, bytes.Length);
        var staging = vk.CreateBuffer(size, VkBufferUsageFlags.TransferSrc, VulkanMemoryUsage.CpuToGpu);
        bytes.CopyTo(new Span<byte>((void*)staging.MappedPointer, bytes.Length));

        var gpuBuffer = vk.CreateBuffer(size, VkBufferUsageFlags.StorageBuffer | VkBufferUsageFlags.TransferDst, VulkanMemoryUsage.GpuOnly);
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

    private void RetireBuffers()
    {
        if (!state.TexelBuffer.Buffer.IsNull)
            vk.Retire(state.TexelBuffer);

        if (!state.TexInfoBuffer.Buffer.IsNull)
            vk.Retire(state.TexInfoBuffer);

        if (!state.ColormapBuffer.Buffer.IsNull)
            vk.Retire(state.ColormapBuffer);

        if (!state.PaletteBuffer.Buffer.IsNull)
            vk.Retire(state.PaletteBuffer);

        state.TexelBuffer = default;
        state.TexInfoBuffer = default;
        state.ColormapBuffer = default;
        state.PaletteBuffer = default;
    }

    private VkDescriptorSetLayout CreateAssetsSetLayout()
    {
        var bindings = stackalloc VkDescriptorSetLayoutBinding[4];
        var stages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment;

        for (uint i = 0; i < 4; i++)
        {
            bindings[i] = new()
            {
                Binding = i,
                DescriptorType = VkDescriptorType.StorageBuffer,
                DescriptorCount = 1,
                StageFlags = stages,
            };
        }

        var info = new VkDescriptorSetLayoutCreateInfo { BindingCount = 4, PBindings = bindings };
        return vk.CreateDescriptorSetLayout(in info);
    }

    private VkDescriptorSet AllocateSet(VkDescriptorPool pool, VkDescriptorSetLayout layout)
    {
        var info = new VkDescriptorSetAllocateInfo { DescriptorPool = pool, DescriptorSetCount = 1, PSetLayouts = &layout };
        VkDescriptorSet set = default;
        vk.Vk.AllocateDescriptorSets(vk.Device, &info, &set).EnsureSuccess("vkAllocateDescriptorSets");
        return set;
    }

    private void WriteDescriptorSet()
    {
        var infos = stackalloc VkDescriptorBufferInfo[4];
        infos[0] = new() { Buffer = state.TexelBuffer.Buffer, Offset = 0, Range = state.TexelBuffer.Size };
        infos[1] = new() { Buffer = state.TexInfoBuffer.Buffer, Offset = 0, Range = state.TexInfoBuffer.Size };
        infos[2] = new() { Buffer = state.ColormapBuffer.Buffer, Offset = 0, Range = state.ColormapBuffer.Size };
        infos[3] = new() { Buffer = state.PaletteBuffer.Buffer, Offset = 0, Range = state.PaletteBuffer.Size };

        var writes = stackalloc VkWriteDescriptorSet[4];

        for (uint i = 0; i < 4; i++)
        {
            writes[i] = new()
            {
                DstSet = state.DescriptorSet,
                DstBinding = i,
                DescriptorCount = 1,
                DescriptorType = VkDescriptorType.StorageBuffer,
                PBufferInfo = &infos[i],
            };
        }

        vk.Vk.UpdateDescriptorSets(vk.Device, 4, writes, 0, null);
    }

    private struct AssetState
    {
        public VkDescriptorSetLayout SetLayout;
        public VkDescriptorPool DescriptorPool;
        public VkDescriptorSet DescriptorSet;
        public VulkanBuffer TexelBuffer;
        public VulkanBuffer TexInfoBuffer;
        public VulkanBuffer ColormapBuffer;
        public VulkanBuffer PaletteBuffer;
        public Dictionary<string, uint> PatchIds;
        public uint FlatBaseId;
        public uint SpriteBaseId;
        public int Version;
        public bool Ready;
    }
}

namespace DoomRE;

/// <summary>Presents 8-bit palette-indexed DOOM framebuffers over Vulkan 1.3 with zero per-frame GPU stalls.</summary>
[App]
public unsafe class AppVulkanPresenter(
    VulkanFrameContext frameContext,
    AppVk vk,
    AppVulkanPipelineBuilder pipelineBuilder)
{
    public const uint ClassicWidth = 320u;
    public const uint ClassicHeight = 200u;
    public const uint PaletteColorCount = 256u;
    public const uint PaletteSetCount = 14u;
    public const uint GammaLevelCount = 5u;
    public const uint PaletteRowCount = PaletteSetCount * GammaLevelCount;
    public const float ClassicDisplayAspect = 4f / 3f;

    private readonly VulkanBuffer[] indexStaging = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private PresenterState state;

    /// <summary>Gets the current indexed framebuffer dimensions in pixels.</summary>
    public Vec2u FramebufferSize => state.FbSize;
    /// <summary>Gets the last presented PLAYPAL palette index (0..13).</summary>
    public int LastPaletteIndex => state.LastPaletteIndex;
    /// <summary>Gets whether the presentation pipeline has been loaded.</summary>
    public bool IsLoaded => !state.IndexImage.Image.IsNull;

    /// <summary>Allocates the presentation pipeline, palette LUT image, and default 320x200 indexed framebuffer.</summary>
    public void Load()
    {
        state.Pipeline = pipelineBuilder.CreatePipeline(frameContext.ColorFormat);
        var paletteSize = new Vec2u(PaletteColorCount, PaletteRowCount);
        (state.PaletteImage, state.PaletteView) = pipelineBuilder.CreateSampledImage(paletteSize, VkFormat.R8g8b8a8Unorm);
        state.PaletteStaging = vk.CreateBuffer(
            PaletteColorCount * PaletteRowCount * 4ul,
            VkBufferUsageFlags.TransferSrc,
            VulkanMemoryUsage.CpuToGpu);
        state.PaletteLayout = VkImageLayout.Undefined;
        FillDefaultGrayscalePalette();
        ResizeFramebuffer((ClassicWidth, ClassicHeight));
    }

    /// <summary>Reallocates the indexed framebuffer image and double-buffered staging slots for <paramref name="size"/>.</summary>
    public void ResizeFramebuffer(Vec2u size)
    {
        if (state.FbSize == size && !state.IndexImage.Image.IsNull)
            return;

        RetireFramebufferResources();
        state.FbSize = size;
        (state.IndexImage, state.IndexView) = pipelineBuilder.CreateSampledImage(size, VkFormat.R8Unorm);
        state.IndexLayout = VkImageLayout.Undefined;
        var byteCount = (ulong)size.X * size.Y;

        for (var i = 0; i < indexStaging.Length; i++)
            indexStaging[i] = vk.CreateBuffer(byteCount, VkBufferUsageFlags.TransferSrc, VulkanMemoryUsage.CpuToGpu);

        pipelineBuilder.UpdateDescriptorSet(state.Pipeline.DescriptorSet, state.IndexView, state.PaletteView);
    }

    /// <summary>Updates the 256x70 RGBA8 palette table (14 PLAYPAL palettes across 5 gamma levels).</summary>
    public void SetPaletteTable(ReadOnlySpan<byte> rgbaBytes)
    {
        var expected = (int)(PaletteColorCount * PaletteRowCount * 4u);

        if (rgbaBytes.Length != expected)
            throw new ArgumentException($"Expected {expected} RGBA palette bytes, got {rgbaBytes.Length}.", nameof(rgbaBytes));

        rgbaBytes.CopyTo(new Span<byte>((void*)state.PaletteStaging.MappedPointer, expected));
        state.PaletteDirty = true;
    }

    /// <summary>Uploads <paramref name="indexedPixels"/> and records the aspect-corrected Vulkan 1.3 present pass.</summary>
    public void Present(ReadOnlySpan<byte> indexedPixels, int paletteIndex, int gammaLevel, float displayAspect)
    {
        if (!frameContext.IsFrameActive)
            return;

        var cmd = frameContext.CommandBuffer;
        var pixelCount = (int)(state.FbSize.X * state.FbSize.Y);
        var slot = frameContext.FrameIndex;
        indexedPixels[..pixelCount].CopyTo(new Span<byte>((void*)indexStaging[slot].MappedPointer, pixelCount));

        UploadImage(cmd, indexStaging[slot].Buffer, state.IndexImage.Image, state.FbSize, ref state.IndexLayout);

        if (state.PaletteDirty)
        {
            UploadImage(
                cmd,
                state.PaletteStaging.Buffer,
                state.PaletteImage.Image,
                (PaletteColorCount, PaletteRowCount),
                ref state.PaletteLayout);
            state.PaletteDirty = false;
        }

        RecordPresentPass(cmd, paletteIndex, gammaLevel, displayAspect);
    }

    private void RecordPresentPass(VkCommandBuffer cmd, int paletteIndex, int gammaLevel, float displayAspect)
    {
        frameContext.EnsureColorAttachmentLayout();
        var extent = frameContext.Extent;
        var clear = new VkClearValue();
        clear.Color.Float32[3] = 1f;
        var colorAttach = new VkRenderingAttachmentInfo
        {
            ImageView = frameContext.ColorImageView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Clear,
            StoreOp = VkAttachmentStoreOp.Store,
            ClearValue = clear,
        };
        var renderInfo = new VkRenderingInfo
        {
            RenderArea = new() { Offset = default, Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = 1,
            PColorAttachments = &colorAttach,
        };

        var api = vk.Vk;
        api.CmdBeginRendering(cmd, &renderInfo);
        BindViewportAndScissor(api, cmd, extent);
        var descSet = state.Pipeline.DescriptorSet;
        api.CmdBindPipeline(cmd, VkPipelineBindPoint.Graphics, state.Pipeline.Pipeline);
        api.CmdBindDescriptorSets(cmd, VkPipelineBindPoint.Graphics, state.Pipeline.PipelineLayout, 0, 1, &descSet, 0, null);
        var push = BuildPresentPushConstants(extent, paletteIndex, gammaLevel, displayAspect);
        var pushSize = (uint)sizeof(DoomPresentPushConstants);
        api.CmdPushConstants(cmd, state.Pipeline.PipelineLayout, VkShaderStageFlags.Fragment, 0, pushSize, &push);
        api.CmdDraw(cmd, 3, 1, 0, 0);
        api.CmdEndRendering(cmd);
        frameContext.MarkRendered();
    }

    private DoomPresentPushConstants BuildPresentPushConstants(VkExtent2D extent, int paletteIndex, int gammaLevel, float displayAspect)
    {
        var clampedPal = Math.Clamp(paletteIndex, 0, (int)PaletteSetCount - 1);
        var clampedGamma = Math.Clamp(gammaLevel, 0, (int)GammaLevelCount - 1);
        state.LastPaletteIndex = clampedPal;
        return new()
        {
            DestRect = ComputeDestRect(extent, displayAspect),
            FramebufferSize = state.FbSize,
            PaletteRow = (uint)(clampedPal + clampedGamma * (int)PaletteSetCount),
            Pad = 0u,
        };
    }

    private void UploadImage(
        VkCommandBuffer cmd,
        VkBuffer staging,
        VkImage image,
        Vec2u size,
        ref VkImageLayout layout)
    {
        var api = vk.Vk;
        Transition(api, cmd, image, layout, VkImageLayout.TransferDstOptimal);
        var copy = new VkBufferImageCopy
        {
            BufferOffset = 0,
            BufferRowLength = 0,
            BufferImageHeight = 0,
            ImageSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
            ImageOffset = default,
            ImageExtent = new() { Width = size.X, Height = size.Y, Depth = 1 },
        };
        api.CmdCopyBufferToImage(cmd, staging, image, VkImageLayout.TransferDstOptimal, 1, &copy);
        Transition(api, cmd, image, VkImageLayout.TransferDstOptimal, VkImageLayout.ShaderReadOnlyOptimal);
        layout = VkImageLayout.ShaderReadOnlyOptimal;
    }

    private void RetireFramebufferResources()
    {
        if (!state.IndexView.IsNull)
            vk.Retire(state.IndexView);

        if (!state.IndexImage.Image.IsNull)
            vk.Retire(state.IndexImage);

        for (var i = 0; i < indexStaging.Length; i++)
        {
            if (!indexStaging[i].Buffer.IsNull)
                vk.Retire(indexStaging[i]);

            indexStaging[i] = default;
        }
    }

    private void FillDefaultGrayscalePalette()
    {
        var dst = new Span<byte>((void*)state.PaletteStaging.MappedPointer, (int)(PaletteColorCount * PaletteRowCount * 4u));

        for (var row = 0; row < PaletteRowCount; row++)
        {
            var rowBase = row * 256 * 4;

            for (var i = 0; i < 256; i++)
            {
                var off = rowBase + i * 4;
                dst[off] = (byte)i;
                dst[off + 1] = (byte)i;
                dst[off + 2] = (byte)i;
                dst[off + 3] = 255;
            }
        }

        state.PaletteDirty = true;
    }

    private static void BindViewportAndScissor(Vk api, VkCommandBuffer cmd, VkExtent2D extent)
    {
        var viewport = new VkViewport { X = 0f, Y = 0f, Width = extent.Width, Height = extent.Height, MinDepth = 0f, MaxDepth = 1f };
        var scissor = new VkRect2D { Offset = default, Extent = extent };
        api.CmdSetViewport(cmd, 0, 1, &viewport);
        api.CmdSetScissor(cmd, 0, 1, &scissor);
    }

    private static void Transition(Vk api, VkCommandBuffer cmd, VkImage image, VkImageLayout oldLayout, VkImageLayout newLayout)
    {
        var (srcStage, srcAccess) = oldLayout == VkImageLayout.ShaderReadOnlyOptimal
            ? (VkPipelineStageFlags.FragmentShader, VkAccessFlags.ShaderRead)
            : oldLayout == VkImageLayout.TransferDstOptimal
                ? (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferWrite)
                : (VkPipelineStageFlags.TopOfPipe, VkAccessFlags.None);
        var (dstStage, dstAccess) = newLayout == VkImageLayout.TransferDstOptimal
            ? (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferWrite)
            : (VkPipelineStageFlags.FragmentShader, VkAccessFlags.ShaderRead);

        var barrier = new VkImageMemoryBarrier
        {
            SrcAccessMask = srcAccess,
            DstAccessMask = dstAccess,
            OldLayout = oldLayout,
            NewLayout = newLayout,
            SrcQueueFamilyIndex = uint.MaxValue,
            DstQueueFamilyIndex = uint.MaxValue,
            Image = image,
            SubresourceRange = new() { AspectMask = VkImageAspectFlags.Color, LevelCount = 1, LayerCount = 1 },
        };
        api.CmdPipelineBarrier(cmd, srcStage, dstStage, VkDependencyFlags.None, 0, null, 0, null, 1, &barrier);
    }

    private static Vec4 ComputeDestRect(VkExtent2D extent, float targetAspect)
    {
        var windowAspect = (float)Math.Max(1u, extent.Width) / Math.Max(1u, extent.Height);

        if (windowAspect > targetAspect)
        {
            var widthFrac = targetAspect / windowAspect;
            var margin = (1f - widthFrac) * 0.5f;
            return (margin, 0f, 1f - margin, 1f);
        }

        var heightFrac = windowAspect / targetAspect;
        var vMargin = (1f - heightFrac) * 0.5f;
        return (0f, vMargin, 1f, 1f - vMargin);
    }

    private struct PresenterState
    {
        public AppVulkanPresentPipeline Pipeline;
        public Vec2u FbSize;
        public VulkanImage IndexImage;
        public VkImageView IndexView;
        public VkImageLayout IndexLayout;
        public VulkanImage PaletteImage;
        public VkImageView PaletteView;
        public VkImageLayout PaletteLayout;
        public VulkanBuffer PaletteStaging;
        public bool PaletteDirty;
        public int LastPaletteIndex;
    }
}

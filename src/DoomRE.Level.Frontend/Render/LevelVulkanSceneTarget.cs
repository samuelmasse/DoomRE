namespace DoomRE;

/// <summary>Owns a scaled offscreen Vulkan 3D color/depth render target and blits it into the native swapchain.</summary>
[Level]
public unsafe class LevelVulkanSceneTarget(VulkanFrameContext frameContext, LevelVk vk)
{
    private const int MinDimension = 64;
    private const int MaxDimension = 8192;

    private TargetState state;

    /// <summary>Gets the active scaled color image.</summary>
    public VkImage ColorImage => state.ColorImage.Image;
    /// <summary>Gets the active scaled color image view.</summary>
    public VkImageView ColorView => state.ColorView;
    /// <summary>Gets the active scaled depth image view.</summary>
    public VkImageView DepthView => state.DepthView;
    /// <summary>Gets the active scaled render extent in pixels.</summary>
    public VkExtent2D Extent => new() { Width = state.Size.X, Height = state.Size.Y };

    /// <summary>Computes the internal 3D scene pixel extent for <paramref name="swapExtent"/> and <paramref name="renderScalePercent"/>.</summary>
    public static VkExtent2D ComputeScaledExtent(VkExtent2D swapExtent, int renderScalePercent)
    {
        var scale = Math.Clamp(renderScalePercent, AppUserSettings.MinRenderScale, AppUserSettings.MaxRenderScale) / 100f;
        var w = (uint)Math.Clamp((int)MathF.Round(swapExtent.Width * scale), MinDimension, MaxDimension);
        var h = (uint)Math.Clamp((int)MathF.Round(swapExtent.Height * scale), MinDimension, MaxDimension);
        return new() { Width = w, Height = h };
    }

    /// <summary>Binds a Y-flipped Vulkan dynamic viewport and clamped scissor rectangle matching <paramref name="vpRect"/>.</summary>
    public static void BindViewportAndScissor(Vk api, VkCommandBuffer cmd, VkExtent2D extent, Box2 vpRect)
    {
        var vpX = MathF.Round(vpRect.Min.X);
        var vpY = MathF.Round(vpRect.Min.Y);
        var vpW = MathF.Max(1f, MathF.Round(vpRect.Size.X));
        var vpH = MathF.Max(1f, MathF.Round(vpRect.Size.Y));
        var vp = new VkViewport { X = vpX, Y = vpY + vpH, Width = vpW, Height = -vpH, MinDepth = 0f, MaxDepth = 1f };
        var sx = Math.Clamp((int)vpX, 0, (int)extent.Width);
        var sy = Math.Clamp((int)vpY, 0, (int)extent.Height);
        var sw = (uint)Math.Clamp((int)vpW, 0, (int)extent.Width - sx);
        var sh = (uint)Math.Clamp((int)vpH, 0, (int)extent.Height - sy);
        var scissor = new VkRect2D { Offset = new() { X = sx, Y = sy }, Extent = new() { Width = sw, Height = sh } };
        api.CmdSetViewport(cmd, 0, 1, &vp);
        api.CmdSetScissor(cmd, 0, 1, &scissor);
    }

    /// <summary>Prepares either the scaled offscreen target or direct swapchain attachments for 3D rendering.</summary>
    public (VkImage ColorImage, VkImageView ColorView, VkImageView DepthView) AcquireAttachments(
        VkCommandBuffer cmd,
        VkExtent2D targetExtent,
        bool scaled)
    {
        if (scaled)
        {
            Prepare(cmd, targetExtent);
            return (state.ColorImage.Image, state.ColorView, state.DepthView);
        }

        frameContext.EnsureColorAttachmentLayout();
        frameContext.EnsureDepthAttachmentLayout();
        return (frameContext.ColorImage, frameContext.ColorImageView, frameContext.DepthImageView);
    }

    /// <summary>Ensures offscreen color and depth images match <paramref name="extent"/> and transitions them for rendering.</summary>
    public void Prepare(VkCommandBuffer cmd, VkExtent2D extent)
    {
        EnsureAllocated(extent);
        var api = vk.Vk;

        if (state.ColorLayout != VkImageLayout.ColorAttachmentOptimal)
        {
            TransitionColor(api, cmd, state.ColorImage.Image, state.ColorLayout, VkImageLayout.ColorAttachmentOptimal);
            state.ColorLayout = VkImageLayout.ColorAttachmentOptimal;
        }

        if (state.DepthLayout != VkImageLayout.DepthAttachmentOptimal)
        {
            TransitionDepth(api, cmd, state.DepthImage.Image, state.DepthLayout, VkImageLayout.DepthAttachmentOptimal);
            state.DepthLayout = VkImageLayout.DepthAttachmentOptimal;
        }
    }

    /// <summary>Blits the rendered scaled 3D scene into the native swapchain image while keeping its layout at ColorAttachmentOptimal.</summary>
    public void BlitToSwapchain(VkCommandBuffer cmd, VkExtent2D swapExtent, int renderScalePercent)
    {
        frameContext.EnsureColorAttachmentLayout();
        var api = vk.Vk;
        var src = state.ColorImage.Image;
        var dst = frameContext.ColorImage;

        TransitionColor(api, cmd, src, VkImageLayout.ColorAttachmentOptimal, VkImageLayout.TransferSrcOptimal);
        TransitionColor(api, cmd, dst, VkImageLayout.ColorAttachmentOptimal, VkImageLayout.TransferDstOptimal);

        var region = new VkImageBlit
        {
            SrcSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
            DstSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
        };
        region.SrcOffsets[0] = default;
        region.SrcOffsets[1] = new() { X = (int)state.Size.X, Y = (int)state.Size.Y, Z = 1 };
        region.DstOffsets[0] = default;
        region.DstOffsets[1] = new() { X = (int)swapExtent.Width, Y = (int)swapExtent.Height, Z = 1 };

        var filter = renderScalePercent <= 50 ? VkFilter.Nearest : VkFilter.Linear;
        api.CmdBlitImage(cmd, src, VkImageLayout.TransferSrcOptimal, dst, VkImageLayout.TransferDstOptimal, 1, &region, filter);

        TransitionColor(api, cmd, dst, VkImageLayout.TransferDstOptimal, VkImageLayout.ColorAttachmentOptimal);
        TransitionColor(api, cmd, src, VkImageLayout.TransferSrcOptimal, VkImageLayout.ColorAttachmentOptimal);
        state.ColorLayout = VkImageLayout.ColorAttachmentOptimal;
        frameContext.MarkRendered();
    }

    private void EnsureAllocated(VkExtent2D extent)
    {
        var target = new Vec2u(Math.Max(1u, extent.Width), Math.Max(1u, extent.Height));

        if (state.Size == target
            && state.ColorFormat == frameContext.ColorFormat
            && state.DepthFormat == frameContext.DepthFormat
            && !state.ColorImage.Image.IsNull)
            return;

        RetireCurrent();
        state.ColorFormat = frameContext.ColorFormat;
        state.DepthFormat = frameContext.DepthFormat;
        state.Size = target;

        var colorInfo = new VkImageCreateInfo
        {
            ImageType = VkImageType.Vk2d,
            Format = state.ColorFormat,
            Extent = new() { Width = target.X, Height = target.Y, Depth = 1 },
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = VkSampleCountFlags.Vk1,
            Tiling = VkImageTiling.Optimal,
            Usage = VkImageUsageFlags.ColorAttachment | VkImageUsageFlags.TransferSrc | VkImageUsageFlags.TransferDst,
            SharingMode = VkSharingMode.Exclusive,
            InitialLayout = VkImageLayout.Undefined,
        };
        state.ColorImage = vk.CreateImage(in colorInfo, VulkanMemoryUsage.GpuOnly);
        var colorViewInfo = new VkImageViewCreateInfo
        {
            Image = state.ColorImage.Image,
            ViewType = VkImageViewType.Vk2d,
            Format = state.ColorFormat,
            SubresourceRange = new() { AspectMask = VkImageAspectFlags.Color, LevelCount = 1, LayerCount = 1 },
        };
        state.ColorView = vk.CreateImageView(in colorViewInfo);

        var depthInfo = new VkImageCreateInfo
        {
            ImageType = VkImageType.Vk2d,
            Format = state.DepthFormat,
            Extent = new() { Width = target.X, Height = target.Y, Depth = 1 },
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = VkSampleCountFlags.Vk1,
            Tiling = VkImageTiling.Optimal,
            Usage = VkImageUsageFlags.DepthStencilAttachment,
            SharingMode = VkSharingMode.Exclusive,
            InitialLayout = VkImageLayout.Undefined,
        };
        state.DepthImage = vk.CreateImage(in depthInfo, VulkanMemoryUsage.GpuOnly);
        var depthViewInfo = new VkImageViewCreateInfo
        {
            Image = state.DepthImage.Image,
            ViewType = VkImageViewType.Vk2d,
            Format = state.DepthFormat,
            SubresourceRange = new() { AspectMask = VkImageAspectFlags.Depth, LevelCount = 1, LayerCount = 1 },
        };
        state.DepthView = vk.CreateImageView(in depthViewInfo);
        state.ColorLayout = VkImageLayout.Undefined;
        state.DepthLayout = VkImageLayout.Undefined;
    }

    private void RetireCurrent()
    {
        if (!state.ColorView.IsNull) vk.Retire(state.ColorView);
        if (!state.ColorImage.Image.IsNull) vk.Retire(state.ColorImage);
        if (!state.DepthView.IsNull) vk.Retire(state.DepthView);
        if (!state.DepthImage.Image.IsNull) vk.Retire(state.DepthImage);
        state.ColorView = default;
        state.ColorImage = default;
        state.DepthView = default;
        state.DepthImage = default;
    }

    private static void TransitionColor(Vk api, VkCommandBuffer cmd, VkImage image, VkImageLayout oldLayout, VkImageLayout newLayout)
    {
        var (srcStage, srcAccess) = oldLayout switch
        {
            VkImageLayout.ColorAttachmentOptimal => (VkPipelineStageFlags.ColorAttachmentOutput, VkAccessFlags.ColorAttachmentWrite),
            VkImageLayout.TransferSrcOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferRead),
            VkImageLayout.TransferDstOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferWrite),
            _ => (VkPipelineStageFlags.TopOfPipe, VkAccessFlags.None),
        };
        var (dstStage, dstAccess) = newLayout switch
        {
            VkImageLayout.ColorAttachmentOptimal => (VkPipelineStageFlags.ColorAttachmentOutput, VkAccessFlags.ColorAttachmentWrite),
            VkImageLayout.TransferSrcOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferRead),
            _ => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferWrite),
        };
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

    private void TransitionDepth(Vk api, VkCommandBuffer cmd, VkImage image, VkImageLayout oldLayout, VkImageLayout newLayout)
    {
        var aspect = state.DepthFormat == VkFormat.D24UnormS8Uint
            ? VkImageAspectFlags.Depth | VkImageAspectFlags.Stencil
            : VkImageAspectFlags.Depth;
        var barrier = new VkImageMemoryBarrier
        {
            SrcAccessMask = VkAccessFlags.None,
            DstAccessMask = VkAccessFlags.DepthStencilAttachmentRead | VkAccessFlags.DepthStencilAttachmentWrite,
            OldLayout = oldLayout,
            NewLayout = newLayout,
            SrcQueueFamilyIndex = uint.MaxValue,
            DstQueueFamilyIndex = uint.MaxValue,
            Image = image,
            SubresourceRange = new() { AspectMask = aspect, LevelCount = 1, LayerCount = 1 },
        };
        api.CmdPipelineBarrier(
            cmd,
            VkPipelineStageFlags.TopOfPipe,
            VkPipelineStageFlags.EarlyFragmentTests,
            VkDependencyFlags.None,
            0, null, 0, null, 1, &barrier);
    }

    private struct TargetState
    {
        public VulkanImage ColorImage;
        public VkImageView ColorView;
        public VkImageLayout ColorLayout;
        public VulkanImage DepthImage;
        public VkImageView DepthView;
        public VkImageLayout DepthLayout;
        public VkFormat ColorFormat;
        public VkFormat DepthFormat;
        public Vec2u Size;
    }
}

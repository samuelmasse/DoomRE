namespace DoomRE;

/// <summary>Copies the opaque Vulkan frame and renders Spectre and partial-invisibility fuzz refraction quads.</summary>
[Level]
public unsafe class LevelVulkanFuzzPass(
    VulkanFrameContext frameContext,
    LevelVk vk,
    AppVulkanAssets assets,
    AppModernPipelines pipelines,
    LevelVulkanSprites sprites)
{
    private FuzzState state;

    /// <summary>Copies the active 3D scene color image and renders all queued Spectre/invisibility fuzz quads.</summary>
    public void Draw(
        int slot,
        VkImage targetColorImage,
        VkImageView targetColorView,
        VkImageView targetDepthView,
        VkExtent2D extent,
        Box2 vpRect,
        Mat4 viewProj)
    {
        if (sprites.FuzzVertexCount <= 0)
            return;

        EnsureSceneCopy(extent);
        CopyTargetToSceneCopy(targetColorImage, extent);
        RecordPass(slot, targetColorView, targetDepthView, extent, vpRect, viewProj);
    }

    private void CopyTargetToSceneCopy(VkImage targetColorImage, VkExtent2D extent)
    {
        var cmd = frameContext.CommandBuffer;
        var api = vk.Vk;

        Transition(api, cmd, targetColorImage, VkImageLayout.ColorAttachmentOptimal, VkImageLayout.TransferSrcOptimal);
        Transition(api, cmd, state.CopyImage.Image, state.CopyLayout, VkImageLayout.TransferDstOptimal);

        var copy = new VkImageCopy
        {
            SrcSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
            DstSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
            Extent = new() { Width = extent.Width, Height = extent.Height, Depth = 1 },
        };
        api.CmdCopyImage(cmd, targetColorImage, VkImageLayout.TransferSrcOptimal, state.CopyImage.Image, VkImageLayout.TransferDstOptimal, 1, &copy);

        Transition(api, cmd, state.CopyImage.Image, VkImageLayout.TransferDstOptimal, VkImageLayout.ShaderReadOnlyOptimal);
        Transition(api, cmd, targetColorImage, VkImageLayout.TransferSrcOptimal, VkImageLayout.ColorAttachmentOptimal);
        state.CopyLayout = VkImageLayout.ShaderReadOnlyOptimal;
    }

    private void RecordPass(
        int slot,
        VkImageView targetColorView,
        VkImageView targetDepthView,
        VkExtent2D extent,
        Box2 vpRect,
        Mat4 viewProj)
    {
        var cmd = frameContext.CommandBuffer;
        var api = vk.Vk;
        var colorAttach = new VkRenderingAttachmentInfo
        {
            ImageView = targetColorView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Load,
            StoreOp = VkAttachmentStoreOp.Store,
        };
        var depthAttach = new VkRenderingAttachmentInfo
        {
            ImageView = targetDepthView,
            ImageLayout = VkImageLayout.DepthAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Load,
            StoreOp = VkAttachmentStoreOp.Store,
        };
        var renderInfo = new VkRenderingInfo
        {
            RenderArea = new() { Offset = default, Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = 1,
            PColorAttachments = &colorAttach,
            PDepthAttachment = &depthAttach,
        };

        api.CmdBeginRendering(cmd, &renderInfo);
        LevelVulkanSceneTarget.BindViewportAndScissor(api, cmd, extent, vpRect);

        var h = pipelines.Handles;
        var sets = stackalloc VkDescriptorSet[2];
        sets[0] = assets.DescriptorSet;
        sets[1] = state.DescSet;
        var push = new DoomFuzzPushConstants
        {
            ViewProj = viewProj,
            ScreenAndFuzz = (extent.Width, extent.Height, ++state.FrameCounter, 0f),
        };
        var stages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment;
        api.CmdBindDescriptorSets(cmd, VkPipelineBindPoint.Graphics, h.FuzzLayout, 0, 2, sets, 0, null);
        api.CmdPushConstants(cmd, h.FuzzLayout, stages, 0, (uint)sizeof(DoomFuzzPushConstants), &push);

        var buf = sprites.GetFuzzBuffer(slot);
        ulong offset = 0;
        api.CmdBindPipeline(cmd, VkPipelineBindPoint.Graphics, h.Fuzz);
        api.CmdBindVertexBuffers(cmd, 0, 1, &buf, &offset);
        api.CmdDraw(cmd, (uint)sprites.FuzzVertexCount, 1, 0, 0);
        api.CmdEndRendering(cmd);
    }

    private void EnsureSceneCopy(VkExtent2D extent)
    {
        var target = new Vec2u(Math.Max(1u, extent.Width), Math.Max(1u, extent.Height));

        if (state.Size == target && !state.CopyImage.Image.IsNull)
            return;

        if (!state.CopyView.IsNull)
            vk.Retire(state.CopyView);

        if (!state.CopyImage.Image.IsNull)
            vk.Retire(state.CopyImage);

        var imgInfo = new VkImageCreateInfo
        {
            ImageType = VkImageType.Vk2d,
            Format = frameContext.ColorFormat,
            Extent = new() { Width = target.X, Height = target.Y, Depth = 1 },
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = VkSampleCountFlags.Vk1,
            Tiling = VkImageTiling.Optimal,
            Usage = VkImageUsageFlags.TransferDst | VkImageUsageFlags.Sampled,
            SharingMode = VkSharingMode.Exclusive,
            InitialLayout = VkImageLayout.Undefined,
        };
        state.CopyImage = vk.CreateImage(in imgInfo, VulkanMemoryUsage.GpuOnly);
        var viewInfo = new VkImageViewCreateInfo
        {
            Image = state.CopyImage.Image,
            ViewType = VkImageViewType.Vk2d,
            Format = frameContext.ColorFormat,
            SubresourceRange = new() { AspectMask = VkImageAspectFlags.Color, LevelCount = 1, LayerCount = 1 },
        };
        state.CopyView = vk.CreateImageView(in viewInfo);
        state.CopyLayout = VkImageLayout.Undefined;
        state.Size = target;

        EnsureDescriptorSet();
        var dInfo = new VkDescriptorImageInfo { ImageView = state.CopyView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };
        var write = new VkWriteDescriptorSet
        {
            DstSet = state.DescSet,
            DstBinding = 0,
            DescriptorCount = 1,
            DescriptorType = VkDescriptorType.SampledImage,
            PImageInfo = &dInfo,
        };
        vk.Vk.UpdateDescriptorSets(vk.Device, 1, &write, 0, null);
    }

    private void EnsureDescriptorSet()
    {
        if (!state.DescSet.IsNull)
            return;

        var poolSize = new VkDescriptorPoolSize { Type = VkDescriptorType.SampledImage, DescriptorCount = 1 };
        var poolInfo = new VkDescriptorPoolCreateInfo { MaxSets = 1, PoolSizeCount = 1, PPoolSizes = &poolSize };
        state.Pool = vk.CreateDescriptorPool(in poolInfo);
        var layout = pipelines.Handles.FuzzSetLayout;
        var alloc = new VkDescriptorSetAllocateInfo { DescriptorPool = state.Pool, DescriptorSetCount = 1, PSetLayouts = &layout };
        VkDescriptorSet set = default;
        vk.Vk.AllocateDescriptorSets(vk.Device, &alloc, &set).EnsureSuccess("vkAllocateDescriptorSets");
        state.DescSet = set;
    }

    private static void Transition(Vk api, VkCommandBuffer cmd, VkImage image, VkImageLayout oldLayout, VkImageLayout newLayout)
    {
        var (srcStage, srcAccess) = oldLayout switch
        {
            VkImageLayout.ColorAttachmentOptimal => (VkPipelineStageFlags.ColorAttachmentOutput, VkAccessFlags.ColorAttachmentWrite),
            VkImageLayout.TransferSrcOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferRead),
            VkImageLayout.TransferDstOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferWrite),
            VkImageLayout.ShaderReadOnlyOptimal => (VkPipelineStageFlags.FragmentShader, VkAccessFlags.ShaderRead),
            _ => (VkPipelineStageFlags.TopOfPipe, VkAccessFlags.None),
        };
        var (dstStage, dstAccess) = newLayout switch
        {
            VkImageLayout.ColorAttachmentOptimal => (VkPipelineStageFlags.ColorAttachmentOutput, VkAccessFlags.ColorAttachmentWrite),
            VkImageLayout.TransferSrcOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferRead),
            VkImageLayout.TransferDstOptimal => (VkPipelineStageFlags.Transfer, VkAccessFlags.TransferWrite),
            _ => (VkPipelineStageFlags.FragmentShader, VkAccessFlags.ShaderRead),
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

    private struct FuzzState
    {
        public VkDescriptorPool Pool;
        public VkDescriptorSet DescSet;
        public VulkanImage CopyImage;
        public VkImageView CopyView;
        public VkImageLayout CopyLayout;
        public Vec2u Size;
        public int FrameCounter;
    }
}

namespace DoomRE;

/// <summary>Native-resolution GPU vertical melt wipe driven by <see cref="AppScreenWipe"/> column timings.</summary>
[App]
public unsafe class AppModernWipe(
    VulkanFrameContext frameContext,
    AppVk vk,
    AppModernPipelines pipelines,
    AppScreenWipe screenWipe)
{
    private readonly VulkanBuffer[] dropBuffers = new VulkanBuffer[VulkanGraphicsSession.FramesInFlight];
    private readonly VkDescriptorSet[] descSets = new VkDescriptorSet[VulkanGraphicsSession.FramesInFlight];
    private WipeState state;

    /// <summary>Captures the active swapchain color image into an offscreen copy for the next modern melt transition.</summary>
    public void CaptureCurrentFrame()
    {
        if (!frameContext.IsFrameActive || !frameContext.HasRenderedTarget || screenWipe.IsActive)
            return;

        EnsureResources();
        var cmd = frameContext.CommandBuffer;
        var api = vk.Vk;
        var extent = frameContext.Extent;

        TransitionImage(api, cmd, frameContext.ColorImage, VkImageLayout.ColorAttachmentOptimal, VkImageLayout.TransferSrcOptimal);
        TransitionImage(api, cmd, state.StartImage.Image, state.StartLayout, VkImageLayout.TransferDstOptimal);

        var copy = new VkImageCopy
        {
            SrcSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
            DstSubresource = new() { AspectMask = VkImageAspectFlags.Color, LayerCount = 1 },
            Extent = new() { Width = extent.Width, Height = extent.Height, Depth = 1 },
        };
        api.CmdCopyImage(
            cmd,
            frameContext.ColorImage,
            VkImageLayout.TransferSrcOptimal,
            state.StartImage.Image,
            VkImageLayout.TransferDstOptimal,
            1,
            &copy);

        TransitionImage(api, cmd, state.StartImage.Image, VkImageLayout.TransferDstOptimal, VkImageLayout.ShaderReadOnlyOptimal);
        TransitionImage(api, cmd, frameContext.ColorImage, VkImageLayout.TransferSrcOptimal, VkImageLayout.ColorAttachmentOptimal);
        state.StartLayout = VkImageLayout.ShaderReadOnlyOptimal;
        state.HasCapturedFrame = true;
    }

    /// <summary>Composites the melting captured start frame over the newly rendered modern frame.</summary>
    public void DrawOverlay(float fraction)
    {
        if (!frameContext.IsFrameActive || !screenWipe.IsActive || !state.HasCapturedFrame)
            return;

        var extent = frameContext.Extent;

        if (extent.Width != state.Size.X || extent.Height != state.Size.Y)
        {
            screenWipe.Cancel();
            return;
        }

        var slot = frameContext.FrameIndex;
        var drops = new Span<float>((void*)dropBuffers[slot].MappedPointer, screenWipe.ColumnPairCount);
        screenWipe.FillNormalizedDrops(drops, fraction);

        frameContext.EnsureColorAttachmentLayout();
        var cmd = frameContext.CommandBuffer;
        var api = vk.Vk;
        var colorAttach = new VkRenderingAttachmentInfo
        {
            ImageView = frameContext.ColorImageView,
            ImageLayout = VkImageLayout.ColorAttachmentOptimal,
            LoadOp = VkAttachmentLoadOp.Load,
            StoreOp = VkAttachmentStoreOp.Store,
        };
        var renderInfo = new VkRenderingInfo
        {
            RenderArea = new() { Offset = default, Extent = extent },
            LayerCount = 1,
            ColorAttachmentCount = 1,
            PColorAttachments = &colorAttach,
        };

        api.CmdBeginRendering(cmd, &renderInfo);
        var vp = new VkViewport { X = 0f, Y = 0f, Width = extent.Width, Height = extent.Height, MinDepth = 0f, MaxDepth = 1f };
        var scissor = new VkRect2D { Offset = default, Extent = extent };
        api.CmdSetViewport(cmd, 0, 1, &vp);
        api.CmdSetScissor(cmd, 0, 1, &scissor);

        var h = pipelines.Handles;
        var set = descSets[slot];
        var push = new DoomWipePushConstants
        {
            ScreenSize = (extent.Width, extent.Height),
            ColumnCount = (uint)screenWipe.ColumnPairCount,
            Pad = 0u,
        };
        var stages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment;
        api.CmdBindPipeline(cmd, VkPipelineBindPoint.Graphics, h.Wipe);
        api.CmdBindDescriptorSets(cmd, VkPipelineBindPoint.Graphics, h.WipeLayout, 0, 1, &set, 0, null);
        api.CmdPushConstants(cmd, h.WipeLayout, stages, 0, (uint)sizeof(DoomWipePushConstants), &push);
        api.CmdDraw(cmd, 3, 1, 0, 0);
        api.CmdEndRendering(cmd);
        frameContext.MarkRendered();
    }

    private void EnsureResources()
    {
        if (!pipelines.IsLoaded)
            pipelines.Load();

        if (state.DescriptorPool.IsNull)
            AllocatePoolAndDropBuffers();

        var extent = frameContext.Extent;
        var target = new Vec2u(Math.Max(1u, extent.Width), Math.Max(1u, extent.Height));

        if (state.Size == target && !state.StartImage.Image.IsNull)
            return;

        if (!state.StartView.IsNull)
            vk.Retire(state.StartView);

        if (!state.StartImage.Image.IsNull)
            vk.Retire(state.StartImage);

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
        state.StartImage = vk.CreateImage(in imgInfo, VulkanMemoryUsage.GpuOnly);
        var viewInfo = new VkImageViewCreateInfo
        {
            Image = state.StartImage.Image,
            ViewType = VkImageViewType.Vk2d,
            Format = frameContext.ColorFormat,
            SubresourceRange = new() { AspectMask = VkImageAspectFlags.Color, LevelCount = 1, LayerCount = 1 },
        };
        state.StartView = vk.CreateImageView(in viewInfo);
        state.StartLayout = VkImageLayout.Undefined;
        state.Size = target;
        state.HasCapturedFrame = false;
        UpdateDescriptorSets();
    }

    private void AllocatePoolAndDropBuffers()
    {
        var sizes = stackalloc VkDescriptorPoolSize[2];
        sizes[0] = new() { Type = VkDescriptorType.SampledImage, DescriptorCount = (uint)descSets.Length };
        sizes[1] = new() { Type = VkDescriptorType.StorageBuffer, DescriptorCount = (uint)descSets.Length };
        var poolInfo = new VkDescriptorPoolCreateInfo { MaxSets = (uint)descSets.Length, PoolSizeCount = 2, PPoolSizes = sizes };
        state.DescriptorPool = vk.CreateDescriptorPool(in poolInfo);

        var layout = pipelines.Handles.WipeSetLayout;
        var dropBytes = (ulong)(screenWipe.ColumnPairCount * sizeof(float));

        for (var i = 0; i < descSets.Length; i++)
        {
            dropBuffers[i] = vk.CreateBuffer(dropBytes, VkBufferUsageFlags.StorageBuffer, VulkanMemoryUsage.CpuToGpu);
            var allocInfo = new VkDescriptorSetAllocateInfo { DescriptorPool = state.DescriptorPool, DescriptorSetCount = 1, PSetLayouts = &layout };
            VkDescriptorSet set = default;
            vk.Vk.AllocateDescriptorSets(vk.Device, &allocInfo, &set).EnsureSuccess("vkAllocateDescriptorSets");
            descSets[i] = set;
        }
    }

    private void UpdateDescriptorSets()
    {
        var writes = stackalloc VkWriteDescriptorSet[2];

        for (var i = 0; i < descSets.Length; i++)
        {
            var imgInfo = new VkDescriptorImageInfo { ImageView = state.StartView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };
            var bufInfo = new VkDescriptorBufferInfo { Buffer = dropBuffers[i].Buffer, Offset = 0, Range = dropBuffers[i].Size };
            writes[0] = new() { DstSet = descSets[i], DstBinding = 0, DescriptorCount = 1, DescriptorType = VkDescriptorType.SampledImage, PImageInfo = &imgInfo };
            writes[1] = new() { DstSet = descSets[i], DstBinding = 1, DescriptorCount = 1, DescriptorType = VkDescriptorType.StorageBuffer, PBufferInfo = &bufInfo };
            vk.Vk.UpdateDescriptorSets(vk.Device, 2, writes, 0, null);
        }
    }

    private static void TransitionImage(Vk api, VkCommandBuffer cmd, VkImage image, VkImageLayout oldLayout, VkImageLayout newLayout)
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

    private struct WipeState
    {
        public VkDescriptorPool DescriptorPool;
        public VulkanImage StartImage;
        public VkImageView StartView;
        public VkImageLayout StartLayout;
        public Vec2u Size;
        public bool HasCapturedFrame;
    }
}

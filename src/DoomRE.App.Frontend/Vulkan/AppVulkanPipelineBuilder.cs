namespace DoomRE;

/// <summary>Builds Vulkan 1.3 pipeline, layouts, and image views for indexed DOOM framebuffer presentation.</summary>
[App]
public unsafe class AppVulkanPipelineBuilder(AppVk vk)
{
    private const string PresentShaderResource = "Shaders/DoomPresent.spv";

    /// <summary>Creates descriptor layout, pipeline layout, descriptor pool, and dynamic-rendering pipeline.</summary>
    public AppVulkanPresentPipeline CreatePipeline(VkFormat colorFormat)
    {
        var bindings = stackalloc VkDescriptorSetLayoutBinding[2];
        bindings[0] = new()
        {
            Binding = 0,
            DescriptorType = VkDescriptorType.SampledImage,
            DescriptorCount = 1,
            StageFlags = VkShaderStageFlags.Fragment,
        };
        bindings[1] = new()
        {
            Binding = 1,
            DescriptorType = VkDescriptorType.SampledImage,
            DescriptorCount = 1,
            StageFlags = VkShaderStageFlags.Fragment,
        };
        var setInfo = new VkDescriptorSetLayoutCreateInfo { BindingCount = 2, PBindings = bindings };
        var setLayout = vk.CreateDescriptorSetLayout(in setInfo);

        var push = new VkPushConstantRange
        {
            StageFlags = VkShaderStageFlags.Fragment,
            Offset = 0,
            Size = (uint)sizeof(DoomPresentPushConstants),
        };
        var pipeLayoutInfo = new VkPipelineLayoutCreateInfo
        {
            SetLayoutCount = 1,
            PSetLayouts = &setLayout,
            PushConstantRangeCount = 1,
            PPushConstantRanges = &push,
        };
        var pipeLayout = vk.CreatePipelineLayout(in pipeLayoutInfo);

        var poolSize = new VkDescriptorPoolSize { Type = VkDescriptorType.SampledImage, DescriptorCount = 4 };
        var poolInfo = new VkDescriptorPoolCreateInfo { MaxSets = 2, PoolSizeCount = 1, PPoolSizes = &poolSize };
        var pool = vk.CreateDescriptorPool(in poolInfo);

        var set = AllocateDescriptorSet(pool, setLayout);
        var module = vk.CreateShaderModule(LoadEmbeddedSpirV(PresentShaderResource));
        var pipeline = BuildGraphicsPipeline(module, pipeLayout, colorFormat);
        vk.Retire(module);
        return new(setLayout, pipeLayout, pool, set, pipeline);
    }

    /// <summary>Creates a 2D GPU-only sampled transfer-destination image and matching color view.</summary>
    public (VulkanImage Image, VkImageView View) CreateSampledImage(Vec2u size, VkFormat format)
    {
        var imgInfo = new VkImageCreateInfo
        {
            ImageType = VkImageType.Vk2d,
            Format = format,
            Extent = new() { Width = Math.Max(1u, size.X), Height = Math.Max(1u, size.Y), Depth = 1 },
            MipLevels = 1,
            ArrayLayers = 1,
            Samples = VkSampleCountFlags.Vk1,
            Tiling = VkImageTiling.Optimal,
            Usage = VkImageUsageFlags.TransferDst | VkImageUsageFlags.Sampled,
            SharingMode = VkSharingMode.Exclusive,
            InitialLayout = VkImageLayout.Undefined,
        };
        var image = vk.CreateImage(in imgInfo, VulkanMemoryUsage.GpuOnly);
        var viewInfo = new VkImageViewCreateInfo
        {
            Image = image.Image,
            ViewType = VkImageViewType.Vk2d,
            Format = format,
            SubresourceRange = new() { AspectMask = VkImageAspectFlags.Color, LevelCount = 1, LayerCount = 1 },
        };
        return (image, vk.CreateImageView(in viewInfo));
    }

    /// <summary>Writes the indexed framebuffer and palette table image views into <paramref name="descriptorSet"/>.</summary>
    public void UpdateDescriptorSet(VkDescriptorSet descriptorSet, VkImageView indexView, VkImageView paletteView)
    {
        var infos = stackalloc VkDescriptorImageInfo[2];
        infos[0] = new() { ImageView = indexView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };
        infos[1] = new() { ImageView = paletteView, ImageLayout = VkImageLayout.ShaderReadOnlyOptimal };

        var writes = stackalloc VkWriteDescriptorSet[2];
        writes[0] = new()
        {
            DstSet = descriptorSet,
            DstBinding = 0,
            DescriptorCount = 1,
            DescriptorType = VkDescriptorType.SampledImage,
            PImageInfo = &infos[0],
        };
        writes[1] = new()
        {
            DstSet = descriptorSet,
            DstBinding = 1,
            DescriptorCount = 1,
            DescriptorType = VkDescriptorType.SampledImage,
            PImageInfo = &infos[1],
        };
        vk.Vk.UpdateDescriptorSets(vk.Device, 2, writes, 0, null);
    }

    private VkDescriptorSet AllocateDescriptorSet(VkDescriptorPool pool, VkDescriptorSetLayout setLayout)
    {
        var allocInfo = new VkDescriptorSetAllocateInfo
        {
            DescriptorPool = pool,
            DescriptorSetCount = 1,
            PSetLayouts = &setLayout,
        };
        VkDescriptorSet set = default;
        vk.Vk.AllocateDescriptorSets(vk.Device, &allocInfo, &set).EnsureSuccess("vkAllocateDescriptorSets");
        return set;
    }

    private VkPipeline BuildGraphicsPipeline(VkShaderModule module, VkPipelineLayout layout, VkFormat colorFormat)
    {
        ReadOnlySpan<byte> vEntry = "vertexMain\0"u8;
        ReadOnlySpan<byte> fEntry = "fragmentMain\0"u8;

        fixed (byte* pV = vEntry)
        fixed (byte* pF = fEntry)
        {
            var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0] = new() { Stage = VkShaderStageFlags.Vertex, Module = module, PName = pV };
            stages[1] = new() { Stage = VkShaderStageFlags.Fragment, Module = module, PName = pF };
            var vertexInput = new VkPipelineVertexInputStateCreateInfo();
            var assembly = new VkPipelineInputAssemblyStateCreateInfo { Topology = VkPrimitiveTopology.TriangleList };
            var viewport = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
            var raster = new VkPipelineRasterizationStateCreateInfo { PolygonMode = VkPolygonMode.Fill, LineWidth = 1f };
            var ms = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = VkSampleCountFlags.Vk1 };
            var mask = VkColorComponentFlags.R | VkColorComponentFlags.G | VkColorComponentFlags.B | VkColorComponentFlags.A;
            var blendAttach = new VkPipelineColorBlendAttachmentState { ColorWriteMask = mask };
            var blend = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, PAttachments = &blendAttach };
            var dyn = stackalloc VkDynamicState[2];
            dyn[0] = VkDynamicState.Viewport;
            dyn[1] = VkDynamicState.Scissor;
            var dynState = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, PDynamicStates = dyn };
            var rendering = new VkPipelineRenderingCreateInfo { ColorAttachmentCount = 1, PColorAttachmentFormats = &colorFormat };
            var info = new VkGraphicsPipelineCreateInfo
            {
                PNext = &rendering,
                StageCount = 2,
                PStages = stages,
                PVertexInputState = &vertexInput,
                PInputAssemblyState = &assembly,
                PViewportState = &viewport,
                PRasterizationState = &raster,
                PMultisampleState = &ms,
                PColorBlendState = &blend,
                PDynamicState = &dynState,
                Layout = layout,
            };
            return vk.CreateGraphicsPipeline(in info);
        }
    }

    private static byte[] LoadEmbeddedSpirV(string resourceName)
    {
        using var stream = typeof(AppVulkanPipelineBuilder).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded SPIR-V shader '{resourceName}'.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }
}

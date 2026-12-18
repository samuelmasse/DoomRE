namespace DoomRE;

/// <summary>Compiles and owns all Vulkan 1.3 modern graphics pipelines once on <see cref="AppVk"/>.</summary>
[App]
public unsafe class AppModernPipelines(VulkanFrameContext frameContext, AppVk vk, AppVulkanAssets assets)
{
    private ModernPipelineSet handles;

    /// <summary>Gets whether modern pipelines have been compiled.</summary>
    public bool IsLoaded => !handles.WorldOpaque.IsNull;
    /// <summary>Gets all compiled pipeline and layout handles.</summary>
    public ModernPipelineSet Handles => handles;

    /// <summary>Creates all modern descriptor layouts, pipeline layouts, and graphics pipelines once at startup.</summary>
    public void Load()
    {
        if (IsLoaded)
            return;

        assets.Load();
        var levelSet = CreateStoragePairLayout();
        var fuzzSet = CreateSingleImageLayout();
        var wipeSet = CreateWipeLayout();

        var assetSet = assets.SetLayout;
        var worldLayout = CreatePipelineLayout([assetSet, levelSet], (uint)sizeof(DoomWorldPushConstants));
        var spriteLayout = CreatePipelineLayout([assetSet], (uint)sizeof(DoomSpritePushConstants));
        var fuzzLayout = CreatePipelineLayout([assetSet, fuzzSet], (uint)sizeof(DoomFuzzPushConstants));
        var layout2D = CreatePipelineLayout([assetSet], (uint)sizeof(Doom2DPushConstants));
        var wipeLayout = CreatePipelineLayout([wipeSet], (uint)sizeof(DoomWipePushConstants));

        var (worldOpaque, worldMasked) = BuildWorldPipelines(worldLayout);
        var (sprite, fuzz) = BuildSpriteAndFuzzPipelines(spriteLayout, fuzzLayout);
        var (quad2D, line2D, wipe) = Build2DAndWipePipelines(layout2D, wipeLayout);

        handles = new(
            levelSet, fuzzSet, wipeSet,
            worldLayout, spriteLayout, fuzzLayout, layout2D, wipeLayout,
            worldOpaque, worldMasked, sprite, fuzz, quad2D, line2D, wipe);
    }

    private (VkPipeline Opaque, VkPipeline Masked) BuildWorldPipelines(VkPipelineLayout layout)
    {
        var mod = LoadShader("Shaders/DoomWorld.spv");
        ReadOnlySpan<VkVertexInputAttributeDescription> attrs =
        [
            new() { Location = 0, Binding = 0, Format = VkFormat.R32g32Sfloat, Offset = 0 },
            new() { Location = 1, Binding = 0, Format = VkFormat.R32g32Sfloat, Offset = 8 },
            new() { Location = 2, Binding = 0, Format = VkFormat.R32g32Sint, Offset = 16 },
            new() { Location = 3, Binding = 0, Format = VkFormat.R32g32Uint, Offset = 24 },
        ];
        var opaque = CreatePipeline(mod, layout, (uint)sizeof(GpuWorldVertex), attrs,
            new(VkPrimitiveTopology.TriangleList, VkCullModeFlags.Back, true, true));
        var masked = CreatePipeline(mod, layout, (uint)sizeof(GpuWorldVertex), attrs,
            new(VkPrimitiveTopology.TriangleList, VkCullModeFlags.None, true, true));
        vk.Retire(mod);
        return (opaque, masked);
    }

    private (VkPipeline Sprite, VkPipeline Fuzz) BuildSpriteAndFuzzPipelines(VkPipelineLayout spriteLayout, VkPipelineLayout fuzzLayout)
    {
        ReadOnlySpan<VkVertexInputAttributeDescription> attrs =
        [
            new() { Location = 0, Binding = 0, Format = VkFormat.R32g32b32Sfloat, Offset = 0 },
            new() { Location = 1, Binding = 0, Format = VkFormat.R32g32Sfloat, Offset = 12 },
            new() { Location = 2, Binding = 0, Format = VkFormat.R32Uint, Offset = 20 },
            new() { Location = 3, Binding = 0, Format = VkFormat.R32Uint, Offset = 24 },
        ];
        var spriteMod = LoadShader("Shaders/DoomSprite.spv");
        var sprite = CreatePipeline(spriteMod, spriteLayout, (uint)sizeof(GpuSpriteVertex), attrs,
            new(VkPrimitiveTopology.TriangleList, VkCullModeFlags.None, true, true));
        vk.Retire(spriteMod);

        var fuzzMod = LoadShader("Shaders/DoomFuzz.spv");
        var fuzz = CreatePipeline(fuzzMod, fuzzLayout, (uint)sizeof(GpuSpriteVertex), attrs,
            new(VkPrimitiveTopology.TriangleList, VkCullModeFlags.None, true, false));
        vk.Retire(fuzzMod);
        return (sprite, fuzz);
    }

    private (VkPipeline Quad2D, VkPipeline Line2D, VkPipeline Wipe) Build2DAndWipePipelines(
        VkPipelineLayout layout2D,
        VkPipelineLayout wipeLayout)
    {
        ReadOnlySpan<VkVertexInputAttributeDescription> attrs2D =
        [
            new() { Location = 0, Binding = 0, Format = VkFormat.R32g32Sfloat, Offset = 0 },
            new() { Location = 1, Binding = 0, Format = VkFormat.R32g32Sfloat, Offset = 8 },
            new() { Location = 2, Binding = 0, Format = VkFormat.R32Uint, Offset = 16 },
            new() { Location = 3, Binding = 0, Format = VkFormat.R32Uint, Offset = 20 },
        ];
        var mod2D = LoadShader("Shaders/DoomModern2D.spv");
        var quad2D = CreatePipeline(mod2D, layout2D, (uint)sizeof(Gpu2DVertex), attrs2D,
            new(VkPrimitiveTopology.TriangleList, VkCullModeFlags.None, false, false));
        var line2D = CreatePipeline(mod2D, layout2D, (uint)sizeof(Gpu2DVertex), attrs2D,
            new(VkPrimitiveTopology.LineList, VkCullModeFlags.None, false, false));
        vk.Retire(mod2D);

        var wipeMod = LoadShader("Shaders/DoomWipe.spv");
        var wipe = CreatePipeline(wipeMod, wipeLayout, 0u, [],
            new(VkPrimitiveTopology.TriangleList, VkCullModeFlags.None, false, false));
        vk.Retire(wipeMod);
        return (quad2D, line2D, wipe);
    }

    private VkDescriptorSetLayout CreateStoragePairLayout()
    {
        var bindings = stackalloc VkDescriptorSetLayoutBinding[2];
        var stages = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment;
        bindings[0] = new() { Binding = 0, DescriptorType = VkDescriptorType.StorageBuffer, DescriptorCount = 1, StageFlags = stages };
        bindings[1] = new() { Binding = 1, DescriptorType = VkDescriptorType.StorageBuffer, DescriptorCount = 1, StageFlags = stages };
        var info = new VkDescriptorSetLayoutCreateInfo { BindingCount = 2, PBindings = bindings };
        return vk.CreateDescriptorSetLayout(in info);
    }

    private VkDescriptorSetLayout CreateSingleImageLayout()
    {
        var binding = new VkDescriptorSetLayoutBinding
        {
            Binding = 0,
            DescriptorType = VkDescriptorType.SampledImage,
            DescriptorCount = 1,
            StageFlags = VkShaderStageFlags.Fragment,
        };
        var info = new VkDescriptorSetLayoutCreateInfo { BindingCount = 1, PBindings = &binding };
        return vk.CreateDescriptorSetLayout(in info);
    }

    private VkDescriptorSetLayout CreateWipeLayout()
    {
        var bindings = stackalloc VkDescriptorSetLayoutBinding[2];
        bindings[0] = new() { Binding = 0, DescriptorType = VkDescriptorType.SampledImage, DescriptorCount = 1, StageFlags = VkShaderStageFlags.Fragment };
        bindings[1] = new() { Binding = 1, DescriptorType = VkDescriptorType.StorageBuffer, DescriptorCount = 1, StageFlags = VkShaderStageFlags.Fragment };
        var info = new VkDescriptorSetLayoutCreateInfo { BindingCount = 2, PBindings = bindings };
        return vk.CreateDescriptorSetLayout(in info);
    }

    private VkPipelineLayout CreatePipelineLayout(ReadOnlySpan<VkDescriptorSetLayout> sets, uint pushSize)
    {
        var push = new VkPushConstantRange
        {
            StageFlags = VkShaderStageFlags.Vertex | VkShaderStageFlags.Fragment,
            Offset = 0,
            Size = pushSize,
        };

        fixed (VkDescriptorSetLayout* pSets = sets)
        {
            var info = new VkPipelineLayoutCreateInfo
            {
                SetLayoutCount = (uint)sets.Length,
                PSetLayouts = pSets,
                PushConstantRangeCount = 1,
                PPushConstantRanges = &push,
            };
            return vk.CreatePipelineLayout(in info);
        }
    }

    private VkPipeline CreatePipeline(
        VkShaderModule module,
        VkPipelineLayout layout,
        uint stride,
        ReadOnlySpan<VkVertexInputAttributeDescription> attrs,
        PipelineOptions opt)
    {
        ReadOnlySpan<byte> vEntry = "vertexMain\0"u8;
        ReadOnlySpan<byte> fEntry = "fragmentMain\0"u8;
        var colorFmt = frameContext.ColorFormat;
        var depthFmt = opt.DepthTest ? frameContext.DepthFormat : VkFormat.Undefined;
        var binding = new VkVertexInputBindingDescription { Binding = 0, Stride = stride, InputRate = VkVertexInputRate.Vertex };
        var mask = VkColorComponentFlags.R | VkColorComponentFlags.G | VkColorComponentFlags.B | VkColorComponentFlags.A;
        var ba = new VkPipelineColorBlendAttachmentState { ColorWriteMask = mask };
        var dyn = stackalloc VkDynamicState[2];
        dyn[0] = VkDynamicState.Viewport;
        dyn[1] = VkDynamicState.Scissor;

        fixed (byte* pV = vEntry)
        fixed (byte* pF = fEntry)
        fixed (VkVertexInputAttributeDescription* pAttrs = attrs)
        {
            var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0] = new() { Stage = VkShaderStageFlags.Vertex, Module = module, PName = pV };
            stages[1] = new() { Stage = VkShaderStageFlags.Fragment, Module = module, PName = pF };
            var vi = BuildVertexInput(stride, &binding, attrs.Length, pAttrs);
            var ia = new VkPipelineInputAssemblyStateCreateInfo { Topology = opt.Topology };
            var vp = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
            var rs = new VkPipelineRasterizationStateCreateInfo
            {
                PolygonMode = VkPolygonMode.Fill,
                CullMode = opt.CullMode,
                FrontFace = VkFrontFace.CounterClockwise,
                LineWidth = 1f,
            };
            var ms = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = VkSampleCountFlags.Vk1 };
            var ds = BuildDepthState(opt);
            var cb = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, PAttachments = &ba };
            var dyns = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, PDynamicStates = dyn };
            var rendering = new VkPipelineRenderingCreateInfo { ColorAttachmentCount = 1, PColorAttachmentFormats = &colorFmt, DepthAttachmentFormat = depthFmt };
            var info = new VkGraphicsPipelineCreateInfo
            {
                PNext = &rendering, StageCount = 2, PStages = stages, PVertexInputState = &vi,
                PInputAssemblyState = &ia, PViewportState = &vp, PRasterizationState = &rs,
                PMultisampleState = &ms, PDepthStencilState = &ds, PColorBlendState = &cb,
                PDynamicState = &dyns, Layout = layout,
            };
            return vk.CreateGraphicsPipeline(in info);
        }
    }

    private static VkPipelineVertexInputStateCreateInfo BuildVertexInput(
        uint stride,
        VkVertexInputBindingDescription* binding,
        int attrCount,
        VkVertexInputAttributeDescription* attrs) => new()
    {
        VertexBindingDescriptionCount = stride > 0 ? 1u : 0u,
        PVertexBindingDescriptions = stride > 0 ? binding : null,
        VertexAttributeDescriptionCount = (uint)attrCount,
        PVertexAttributeDescriptions = attrCount > 0 ? attrs : null,
    };

    private static VkPipelineDepthStencilStateCreateInfo BuildDepthState(PipelineOptions opt) => new()
    {
        DepthTestEnable = opt.DepthTest ? VkBool32.True : VkBool32.False,
        DepthWriteEnable = opt.DepthWrite ? VkBool32.True : VkBool32.False,
        DepthCompareOp = VkCompareOp.LessOrEqual,
    };

    private VkShaderModule LoadShader(string resourceName)
    {
        using var stream = typeof(AppModernPipelines).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded SPIR-V shader '{resourceName}'.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return vk.CreateShaderModule(bytes);
    }

    private readonly record struct PipelineOptions(
        VkPrimitiveTopology Topology,
        VkCullModeFlags CullMode,
        bool DepthTest,
        bool DepthWrite);
}

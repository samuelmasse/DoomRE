namespace DoomRE;

/// <summary>Cohesive bundle of Vulkan descriptor layouts, pipeline layouts, and compiled pipelines for the modern renderer.</summary>
public readonly record struct ModernPipelineSet(
    VkDescriptorSetLayout LevelSetLayout,
    VkDescriptorSetLayout FuzzSetLayout,
    VkDescriptorSetLayout WipeSetLayout,
    VkPipelineLayout WorldLayout,
    VkPipelineLayout SpriteLayout,
    VkPipelineLayout FuzzLayout,
    VkPipelineLayout Layout2D,
    VkPipelineLayout WipeLayout,
    VkPipeline WorldOpaque,
    VkPipeline WorldMasked,
    VkPipeline Sprite,
    VkPipeline Fuzz,
    VkPipeline Quad2D,
    VkPipeline Line2D,
    VkPipeline Wipe);

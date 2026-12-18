namespace DoomRE;

/// <summary>Level-scoped Vulkan resource ownership layer parented to <see cref="WorldVk"/>.</summary>
[Level]
public class LevelVk(WorldVk parent) : VkLayer(parent);

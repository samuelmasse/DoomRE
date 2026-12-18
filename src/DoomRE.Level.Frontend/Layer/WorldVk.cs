namespace DoomRE;

/// <summary>World-scoped Vulkan resource ownership layer parented to <see cref="AppVk"/>.</summary>
[World]
public class WorldVk(AppVk parent) : VkLayer(parent);

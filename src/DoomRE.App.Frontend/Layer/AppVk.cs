namespace DoomRE;

/// <summary>Application-scoped Vulkan resource ownership layer parented to <see cref="RootVk"/>.</summary>
[App]
public class AppVk(RootVk root) : VkLayer(root);

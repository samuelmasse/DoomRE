namespace DoomRE;

/// <summary>Disposes <see cref="WorldVk"/> and child level Vulkan layers on world unload.</summary>
[WorldLoader]
public class WorldFrontendUnloader(WorldVk vk)
{
    /// <summary>Releases all world-scoped Vulkan resources.</summary>
    public void Run() => vk.Dispose();
}

namespace DoomRE;

/// <summary>Disposes <see cref="LevelVk"/> on map transition or quit.</summary>
[LevelLoader]
public class LevelFrontendUnloader(LevelVk vk)
{
    /// <summary>Releases all level-scoped Vulkan resources.</summary>
    public void Run() => vk.Dispose();
}

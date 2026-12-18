namespace DoomRE;

/// <summary>Releases application-scoped audio and Vulkan resources in one sweep.</summary>
[AppLoader]
public class AppFrontendUnloader(AppSettingsStore settingsStore, AppAudio audio, AppVk vk)
{
    /// <summary>Persists user settings and disposes <see cref="AppAudio"/> and <see cref="AppVk"/>.</summary>
    public void Run()
    {
        settingsStore.Save();
        audio.Dispose();
        vk.Dispose();
    }
}

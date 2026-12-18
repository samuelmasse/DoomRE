namespace DoomRE;

/// <summary>Initializes application-scoped Vulkan presentation, palette LUT, and audio mixer resources.</summary>
[AppLoader]
public class AppFrontendLoader(
    Log log,
    AppSettingsStore settingsStore,
    AppWadContent wadContent,
    AppRemasterAssets remasterAssets,
    AppVulkanPresenter presenter,
    AppVulkanAssets vulkanAssets,
    AppModernPipelines modernPipelines,
    AppAudio audio)
{
    /// <summary>Loads persisted config, discovers remaster assets, initializes Classic and Modern Vulkan pipelines, and opens audio.</summary>
    public void Run()
    {
        settingsStore.Load();
        remasterAssets.InitializeExtras();

        if (remasterAssets.HasExtrasMusic)
            log.Info($"Detected remaster extras.wad ({remasterAssets.TrackCount} TRAKINFO track mappings).");

        presenter.Load();
        vulkanAssets.Load();
        modernPipelines.Load();

        if (wadContent.IsLoaded)
        {
            remasterAssets.ReloadForActiveWad();

            if (remasterAssets.WidescreenPatches.Count > 0)
                log.Info($"Loaded {remasterAssets.WidescreenPatches.Count} Modern widescreen remaster patches.");

            presenter.SetPaletteTable(wadContent.Palettes.BuildGpuPaletteTable());
            vulkanAssets.Reload();
        }

        audio.Open();
    }
}

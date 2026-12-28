return GameLauncher.RunRelease<RootLoadState>(
    new()
    {
        GameName = DoomLaunchRegistration.GameName,
        EnvPrefix = DoomLaunchRegistration.EnvPrefix,
        Description = DoomLaunchRegistration.Description,
        CreateGraphicsHost = static () => new GlfwVulkanHost(),
        ConfigureConfig = DoomLaunchRegistration.Configure,
        CreateSharedSetups = static (_, _) =>
        [
            new UiSetup(),
            new EngineShortcutsSetup(),
            new PerfOverlaySetup(new()
            {
                CycleBindings = [InputBinding.Key(Keys.GraveAccent)],
                Corner = PerfOverlayCorner.TopRight,
                Theme = PerfOverlayTheme.Slate,
            }),
        ],
    },
    args);

return GameLauncher.RunDev<TasWatchLoadState>(
    new()
    {
        GameName = DoomLaunchRegistration.GameName,
        EnvPrefix = DoomLaunchRegistration.EnvPrefix,
        Description = "DoomRE interactive DSDA TAS watcher.",
        CreateGraphicsHost = static () => new GlfwVulkanHost(),
        ConfigureConfig = static builder =>
        {
            DoomLaunchRegistration.Configure(builder);
            builder.Add<TasWatchConfig>();
        },
        CreateSharedSetups = static (_, _) =>
        [
            new UiSetup(),
            new EngineShortcutsSetup(),
        ],
        ConfigureRoot = static root => root.Add(new RootFailSafeConfig { Enabled = false }),
    },
    args);

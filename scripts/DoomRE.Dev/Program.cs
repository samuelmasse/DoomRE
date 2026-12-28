var bridge = new BridgeSetup("DoomRE")
    .WithHost(static (root, host) =>
    {
        var lookup = new DoomREBridgeLookup(root.Get<InjectorScopeGraph>());
        host.AddDescriber(new DoomREBridgeDescriber(lookup));
        host.AddSpatialView(new DoomREBridgeSpatialView(lookup, root.Get<RootCanvas>()));
        host.AddMutationHook(new DoomREBridgeMutationHook(lookup));
        host.AddGpuInspector(new DoomREBridgeGpuInspector(lookup));
        host.AddSectionProvider(new DoomREBridgeSections(lookup, new DoomREBridgeLevelSections(lookup)));
        host.SetClockControl(new DoomREBridgeClock(lookup));
        host.AddActionProvider(new DoomREBridgeActions(lookup, new DoomREBridgeLevelActions(lookup)));
        host.AddPerfProvider(new DoomREBridgePerfProvider(lookup));
    });

return GameLauncher.RunDev<RootLoadState>(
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
        ConfigureRoot = static root => root.Add(new RootFailSafeConfig { Enabled = false }),
    },
    args,
    bridge);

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

var perfOverlay = new PerfOverlaySetup(new()
{
    CycleBindings = [InputBinding.Key(Keys.GraveAccent)],
    Corner = PerfOverlayCorner.TopRight,
    Theme = PerfOverlayTheme.Slate,
});

RootLoop.Run<RootLoadState>(new GlfwVulkanHost(), [new UiSetup(), new EngineShortcutsSetup(), perfOverlay, bridge], static root =>
{
    root.Add(new RootFailSafeConfig { Enabled = false });
});

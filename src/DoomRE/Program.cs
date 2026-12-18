var userPaths = new GameUserPaths("DoomRE");

RootLoop.Run<RootLoadState>(
    new GlfwVulkanHost(),
    new UiSetup(),
    new EngineShortcutsSetup(),
    new PerfOverlaySetup(new()
    {
        CycleBindings = [InputBinding.Key(Keys.GraveAccent)],
        Corner = PerfOverlayCorner.TopRight,
        Theme = PerfOverlayTheme.Slate,
    }),
    new WindowConfigSetup(userPaths.WindowConfigPath),
    new InputConfigSetup(userPaths.ControlsConfigPath));

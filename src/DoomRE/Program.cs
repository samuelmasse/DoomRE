RootLoop.Run<RootLoadState>(
    new GlfwVulkanHost(),
    new UiSetup(),
    new PerfOverlaySetup(new()
    {
        CycleBindings = [InputBinding.Key(Keys.GraveAccent)],
        Corner = PerfOverlayCorner.TopRight,
        Theme = PerfOverlayTheme.Slate,
    }),
    new WindowConfigSetup(new AppUserPaths().WindowConfigPath));

RootLoop.Run<RootLoadState>(
    new GlfwVulkanHost(),
    new UiSetup(),
    new PerfOverlaySetup(new()
    {
        CycleKey = Keys.GraveAccent,
        HotkeyLabel = "~",
        Corner = PerfOverlayCorner.TopRight,
        Theme = PerfOverlayTheme.Slate,
    }),
    new WindowConfigSetup(new AppUserPaths().WindowConfigPath));

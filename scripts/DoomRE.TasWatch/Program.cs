RootLoop.Run<TasWatchLoadState>(new GlfwVulkanHost(), [new UiSetup(), new EngineShortcutsSetup()], static root =>
{
    root.Add(new RootFailSafeConfig { Enabled = false });
});

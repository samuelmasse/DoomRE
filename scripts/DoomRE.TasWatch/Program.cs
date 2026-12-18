RootLoop.Run<TasWatchLoadState>(new GlfwVulkanHost(), [new UiSetup()], static root =>
{
    root.Add(new RootFailSafeConfig { Enabled = false });
});

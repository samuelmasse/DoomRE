namespace DoomRE;

/// <summary>Mounts and instantaneously toggles the custom DOOM AlvorKit.UI menu overlay in modern mode.</summary>
[App]
public class AppDoomMenuHost(
    RootUi ui,
    AppUserSettings settings,
    ClassicMenuOverlay menu,
    AppDoomMenu doomMenu)
{
    private EntMut container;
    private EntMut activePageRoot;
    private ClassicMenuKind mountedPage;
    private bool hasMountedPage;
    private bool allowVisible;

    /// <summary>Updates visibility and synchronizes the active custom DOOM UI page with zero work when hidden.</summary>
    public void Sync(bool allowInState)
    {
        allowVisible = allowInState;
        var shouldShow = allowVisible && menu.IsOpen && settings.RenderMode == DoomRenderMode.Modern;

        if (!shouldShow)
        {
            if (container.IsAlive)
                container.IsDisabledFV = true;

            return;
        }

        EnsureContainer();
        container.IsDisabledFV = false;
        var page = menu.State.Page;

        if (hasMountedPage && mountedPage == page && activePageRoot.IsAlive)
            return;

        if (activePageRoot.IsAlive)
            NodesRemove(container, activePageRoot);

        activePageRoot = doomMenu.Create(container, page);
        mountedPage = page;
        hasMountedPage = true;
    }

    /// <summary>Immediately hides the custom DOOM menu overlay (e.g. when entering Classic mode or Game Picker).</summary>
    public void Hide()
    {
        allowVisible = false;

        if (container.IsAlive)
            container.IsDisabledFV = true;
    }

    /// <summary>Detaches the custom DOOM menu mount cleanly on application shutdown.</summary>
    public void Destroy()
    {
        if (container.IsAlive)
            NodesRemove(ui.Default.Root, container);

        container = default;
        activePageRoot = default;
        hasMountedPage = false;
    }

    private void EnsureContainer()
    {
        if (container.IsAlive)
            return;

        Node(ui.Default.Root, out container)
            .SizeRelativeV(Vec2.One)
            .IsDisabledV(true);
    }
}

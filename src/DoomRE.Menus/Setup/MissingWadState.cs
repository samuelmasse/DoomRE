namespace DoomRE;

/// <summary>Interactive AlvorKit UI setup state shown when no DOOM IWAD is found, auto-launching once one appears.</summary>
[App]
public class MissingWadState(
    IGraphicsSession graphics,
    RootScreen screen,
    RootUi ui,
    RootBlendUi blend,
    GameUserPaths userPaths,
    AppControls controls,
    AppLaunchOptions options,
    AppInstallation installation,
    AppWorldLifecycle lifecycle,
    AppStart start,
    AppMissingWadMenu menu) : State
{
    private const double PollIntervalSeconds = 1.0;
    private const string SteamStoreUrl = "https://store.steampowered.com/app/2280";
    private const string FreedoomDownloadUrl = "https://freedoom.github.io/download.html";

    private EntMut panel;
    private InputContextLease launcherLease;
    private double pollTimer;
    private string status = "Watching My Games and Steam — drop a WAD to launch automatically.";
    private string? pendingPath;
    private long pendingSize;

    /// <inheritdoc />
    public override void Load()
    {
        launcherLease = controls.LauncherContext.Acquire();
        userPaths.EnsureCreated();
        Directory.CreateDirectory(userPaths.GameDataDirectory);
        var props = new AppMissingWadProps(
            userPaths.GameDataDirectory,
            options.IwadPath,
            () => status,
            OpenGameDataFolder,
            OpenSteam,
            OpenFreedoom,
            () => TryScanAndLaunch(true),
            screen.Close);
        panel = menu.Create(ui.Default.Root, props);
    }

    /// <inheritdoc />
    public override void Unload()
    {
        launcherLease.Dispose();

        if (panel.IsAlive)
            NodesRemove(ui.Default.Root, panel);
    }

    /// <inheritdoc />
    public override void Update(double time)
    {
        if (controls.LauncherBack.WasPressed)
        {
            screen.Close();
            return;
        }

        if (controls.LauncherRescan.WasPressed)
        {
            TryScanAndLaunch(true);
            return;
        }

        pollTimer += time;

        if (pollTimer < PollIntervalSeconds)
            return;

        pollTimer = 0.0;
        TryScanAndLaunch(false);
    }

    /// <inheritdoc />
    public override void Render() => graphics.Clear(blend.S.Palette.AppBackground);

    private void OpenGameDataFolder()
    {
        userPaths.EnsureCreated();
        Directory.CreateDirectory(userPaths.GameDataDirectory);
        LaunchExternal(userPaths.GameDataDirectory);
        status = "Opened My Games/DoomRE/GameData — drop a .wad file to launch.";
    }

    private void OpenSteam()
    {
        LaunchExternal(SteamStoreUrl);
        status = "Opened Steam store — DoomRE will detect the install automatically.";
    }

    private void OpenFreedoom()
    {
        LaunchExternal(FreedoomDownloadUrl);
        status = "Opened Freedoom download page — extract .wad into GameData/.";
    }

    private void TryScanAndLaunch(bool manual)
    {
        if (!installation.TryResolveIwad(options, out var iwadPath, out _))
        {
            pendingPath = null;
            pendingSize = 0;

            if (manual)
                status = "No IWAD found yet — drop a .wad into GameData/ or install on Steam.";

            return;
        }

        var info = new FileInfo(iwadPath);

        if (!info.Exists || info.Length < 12)
            return;

        var settled = (DateTime.UtcNow - info.LastWriteTimeUtc).TotalSeconds >= 0.75
            || (string.Equals(pendingPath, iwadPath, StringComparison.OrdinalIgnoreCase) && pendingSize == info.Length);

        if (!settled)
        {
            pendingPath = iwadPath;
            pendingSize = info.Length;
            status = $"Detected {Path.GetFileName(iwadPath)} — waiting for copy to finish...";
            return;
        }

        lifecycle.LoadInitialIwad(iwadPath);
        start.EnterGame();
    }

    private static void LaunchExternal(string target)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(target) { UseShellExecute = true }
            : OperatingSystem.IsMacOS()
                ? new ProcessStartInfo("open", target) { UseShellExecute = false }
                : new ProcessStartInfo("xdg-open", target) { UseShellExecute = false };

        using var _ = Process.Start(startInfo);
    }
}

namespace DoomRE;

/// <summary>Interactive AlvorKit UI state for picking a TAS, watching it to completion, and picking the next one.</summary>
[App]
public class TasWatchState(
    IGraphicsSession graphics,
    RootScreen screen,
    RootState rootState,
    RootUi ui,
    RootBlendUi blend,
    AppScope app,
    AppControls controls,
    AppWadContent wadContent,
    AppAudio audio,
    AppWorldLifecycle lifecycle,
    TasWatchSession tasSession,
    TasWatchCatalog catalog,
    TasWatchMenu menu) : State
{
    private readonly DigitalAction[] quickLaunch = DefineQuickLaunch(controls.Actions);
    private EntMut panel;
    private InputContextLease launcherLease;
    private InputContextLease demoLease;
    private InputContextLease tasLease;
    private List<TasWatchRow> rows = [];
    private TasEntry? pendingLaunch;
    private bool pendingDownloadAll;
    private bool needsRebuild;

    /// <inheritdoc />
    public override void Load()
    {
        audio.StopAll();
        launcherLease = controls.LauncherContext.Acquire();
        demoLease = controls.DemoPlaybackContext.Acquire();
        tasLease = controls.Actions.DefineContext("TasWatch", InputPriority.Ui, InputBlockPolicy.PassThrough, false).Acquire();
        lifecycle.BindDemoCompleteHandler(OnDemoComplete);
        RefreshAndBuild();
    }

    /// <inheritdoc />
    public override void Unload()
    {
        tasLease.Dispose();
        demoLease.Dispose();
        launcherLease.Dispose();
        DestroyPanel();
    }

    /// <inheritdoc />
    public override void Update(double time)
    {
        audio.Update(time);

        if (pendingDownloadAll)
        {
            pendingDownloadAll = false;
            DownloadMissingDemos();
            RefreshAndBuild();
            return;
        }

        if (pendingLaunch != null)
        {
            var entry = pendingLaunch;
            pendingLaunch = null;
            LaunchTas(entry);
            return;
        }

        if (needsRebuild)
        {
            needsRebuild = false;
            RefreshAndBuild();
        }

        HandleKeyboardShortcuts();
    }

    /// <inheritdoc />
    public override void Render() => graphics.Clear(blend.S.Palette.AppBackground);

    private void HandleKeyboardShortcuts()
    {
        if (controls.LauncherBack.WasPressed)
        {
            screen.Close();
            return;
        }

        var speedStep = controls.DemoSpeed.DigitalStep;

        if (speedStep != 0)
        {
            SelectSpeed(DemoPlaybackControls.StepSpeed(tasSession.SelectedSpeed, speedStep));
            return;
        }

        for (var i = 0; i < Math.Min(quickLaunch.Length, rows.Count); i++)
        {
            if (quickLaunch[i].WasPressed)
            {
                pendingLaunch = rows[i].Entry;
                return;
            }
        }
    }

    private static DigitalAction[] DefineQuickLaunch(RootInputActions actions)
    {
        actions.DefineContext("TasWatch", InputPriority.Ui, InputBlockPolicy.PassThrough, false);
        var handles = new DigitalAction[9];

        for (var i = 0; i < handles.Length; i++)
            handles[i] = actions.DefineDigital("TasWatch", $"Launch{i + 1}", $"Launch TAS {i + 1}", InputBinding.Key(Keys.D1 + i));

        return handles;
    }

    private void RefreshAndBuild()
    {
        DestroyPanel();
        var entries = catalog.LoadEntries();
        rows = [];
        var hasMissing = false;

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var cached = catalog.IsCached(entry);
            var hasIwad = catalog.FindIwadPath(entry.IwadFileName) != null;

            if (!cached && !string.IsNullOrWhiteSpace(entry.ArchiveUrl))
                hasMissing = true;

            rows.Add(new(i + 1, entry, cached, hasIwad));
        }

        var props = new TasWatchProps(
            rows,
            tasSession.SelectedSpeed,
            catalog.TasDirectory,
            () => tasSession.Banner,
            tasSession.BannerIsCompletion,
            SelectSpeed,
            entry => pendingLaunch = entry,
            () => pendingDownloadAll = true,
            hasMissing,
            screen.Close);
        panel = menu.Create(ui.Default.Root, props);
    }

    private void SelectSpeed(float speed)
    {
        tasSession.SelectedSpeed = speed;
        needsRebuild = true;
    }

    private void LaunchTas(TasEntry entry)
    {
        var iwadPath = catalog.FindIwadPath(entry.IwadFileName);

        if (iwadPath == null)
        {
            tasSession.SetInfo($"Cannot launch '{entry.Title}': {entry.IwadFileName} was not found in My Games or Steam.");
            needsRebuild = true;
            return;
        }

        if (!catalog.TryEnsureDemo(entry, out var lmpPath, out var error))
        {
            tasSession.SetInfo($"Cannot launch '{entry.Title}': {error}");
            needsRebuild = true;
            return;
        }

        if (!string.Equals(wadContent.IwadPath, iwadPath, StringComparison.OrdinalIgnoreCase))
            lifecycle.LoadIwadForSession(iwadPath);

        var demo = WadDemo.Parse(File.ReadAllBytes(lmpPath));
        tasSession.BeginRun(entry);
        lifecycle.StartDemoPlayback(demo);
        lifecycle.ActiveWorld?.Get<WorldSimulationClock>().SetSpeed(tasSession.SelectedSpeed);
    }

    private void DownloadMissingDemos()
    {
        var fetched = 0;
        var failed = 0;

        foreach (var row in rows)
        {
            if (row.IsCached || string.IsNullOrWhiteSpace(row.Entry.ArchiveUrl))
                continue;

            if (catalog.TryEnsureDemo(row.Entry, out _, out _))
                fetched++;
            else failed++;
        }

        tasSession.SetInfo(failed == 0
            ? $"Downloaded {fetched} TAS demo(s) into {catalog.TasDirectory}."
            : $"Downloaded {fetched} TAS demo(s); {failed} download(s) failed.");
    }

    private void OnDemoComplete(DemoCompletionSummary summary)
    {
        var mode = wadContent.Identity.Mode;
        tasSession.CompleteRun(summary, mode);
        lifecycle.UnloadWorld();
        audio.StopAll();
        rootState.Current = app.New<TasWatchState>();
    }

    private void DestroyPanel()
    {
        if (panel.IsAlive)
            NodesRemove(ui.Default.Root, panel);
    }
}

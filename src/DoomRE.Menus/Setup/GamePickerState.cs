namespace DoomRE;

/// <summary>Interactive AlvorKit UI state letting the player choose which installed DOOM IWAD and optional PWADs to launch.</summary>
[App]
public class GamePickerState(
    IGraphicsSession graphics,
    RootScreen screen,
    RootPerf perf,
    RootUi ui,
    RootBlendUi blend,
    GameUserPaths userPaths,
    AppControls controls,
    AppWadContent wadContent,
    AppInstallation installation,
    AppWorldLifecycle lifecycle,
    AppStart start,
    AppGamePickerMenu menu,
    AppDisplaySettingsMenu displaySettingsMenu) : State
{
    private const double PollIntervalSeconds = 1.0;
    private const int FilterThreshold = 8;
    private const int MaxLocationLength = 52;

    private readonly List<string> enabledPwads = [];
    private AppGamePickerHandle? handle;
    private AppDisplaySettingsHandle? settingsHandle;
    private List<AppGamePickerGroup> groups = [];
    private List<AppGamePickerRow> rows = [];
    private List<AppGamePickerMod> mods = [];
    private string modsLocation = string.Empty;
    private InputContextLease launcherLease;
    private InputContextLease textEntryLease;
    private PickerUiState state;

    /// <inheritdoc />
    public override void Load()
    {
        state = new() { KeyboardIndex = -1, Filter = string.Empty };
        launcherLease = controls.LauncherContext.Acquire();
        RefreshCatalog(true);
        RebuildUi();
    }

    /// <inheritdoc />
    public override void Unload()
    {
        textEntryLease.Dispose();
        launcherLease.Dispose();
        DestroyPanel();
    }

    /// <inheritdoc />
    public override void Update(double time)
    {
        SyncTextEntryLease();

        if (state.PendingLaunch.HasValue)
        {
            var chosen = state.PendingLaunch.Value;
            state.PendingLaunch = null;
            LaunchWad(chosen);
            return;
        }

        if (HandleInput())
            return;

        state.PollTimer += time;

        if (state.PollTimer < PollIntervalSeconds)
            return;

        state.PollTimer = 0.0;

        if (RefreshCatalog(false))
            RebuildUi();
    }

    /// <inheritdoc />
    public override void Render() => graphics.Clear(blend.S.Palette.AppBackground);

    private bool HandleInput()
    {
        if (perf.IsCapturingInput)
            return true;

        if (state.ShowSettings)
        {
            if (controls.LauncherBack.WasPressed && !IsSettingsOverlayBusy())
                CloseSettings();
            return true;
        }

        var filterFocused = handle?.FilterField is { IsAlive: true, IsFocusedR: true };
        if (controls.LauncherBack.WasPressed && !filterFocused) { CancelOrQuit(); return true; }
        if (rows.Count == 0) return false;

        var navStep = controls.LauncherNavigate.DigitalStep;

        if (navStep != 0)
        {
            MoveSelection(navStep);
            return true;
        }

        if (controls.LauncherConfirm.WasPressed
            && state.KeyboardIndex >= 0
            && state.KeyboardIndex < rows.Count
            && MatchesFilter(rows[state.KeyboardIndex]))
        {
            state.PendingLaunch = rows[state.KeyboardIndex].Wad;
            return true;
        }

        return false;
    }

    private void SyncTextEntryLease()
    {
        var typing = (handle?.FilterField is { IsAlive: true, IsFocusedR: true })
            || (state.ShowSettings && IsSettingsOverlayBusy());

        if (typing && !textEntryLease.IsActive)
            textEntryLease = controls.Actions.TextEntryContext.Acquire();
        else if (!typing && textEntryLease.IsActive)
            textEntryLease.Dispose();
    }

    private void MoveSelection(int delta)
    {
        List<int> visible = [];

        for (var i = 0; i < rows.Count; i++)
        {
            if (MatchesFilter(rows[i]))
                visible.Add(i);
        }

        if (visible.Count == 0)
        {
            state.KeyboardIndex = -1;
            return;
        }

        var currentPos = visible.IndexOf(state.KeyboardIndex);
        int nextPos;

        if (currentPos < 0)
            nextPos = delta > 0 ? 0 : visible.Count - 1;
        else nextPos = (currentPos + delta + visible.Count) % visible.Count;

        state.KeyboardIndex = visible[nextPos];
        EnsureVisible(state.KeyboardIndex);
    }

    private void EnsureVisible(int targetIndex)
    {
        if (handle == null || !handle.ListViewport.IsAlive)
            return;

        var y = AppGamePickerMenu.ListPaddingY;
        var lastGroup = -1;

        for (var i = 0; i < rows.Count; i++)
        {
            if (!MatchesFilter(rows[i]))
                continue;

            if (rows[i].GroupIndex != lastGroup)
            {
                y += AppGamePickerMenu.GroupHeaderHeight;
                lastGroup = rows[i].GroupIndex;
            }

            if (i == targetIndex)
            {
                handle.ListScroll.EnsureVisible(y, y + AppGamePickerMenu.RowHeight, handle.ListViewport.SizeR.Y);
                return;
            }

            y += AppGamePickerMenu.RowHeight;
        }
    }

    private bool RefreshCatalog(bool initial)
    {
        var nextIwads = installation.DiscoverLaunchableIwads();
        var nextPwads = installation.DiscoverPwads();
        var changed = initial
            || !AppGamePickerCatalog.SameRowPaths(rows, nextIwads)
            || !AppGamePickerCatalog.SameModPaths(mods, nextPwads);

        if (!changed)
            return false;

        (groups, rows) = AppGamePickerCatalog.BuildGroupsAndRows(nextIwads, MaxLocationLength);
        mods = AppGamePickerCatalog.BuildModRows(nextPwads);
        modsLocation = AppGamePickerCatalog.BuildLocationLabel(nextPwads, MaxLocationLength);
        state.KeyboardIndex = -1;
        return true;
    }

    private void RebuildUi()
    {
        DestroyPanel();

        if (state.ShowSettings)
        {
            settingsHandle = displaySettingsMenu.Create(ui.Default.Root, CloseSettings);
            return;
        }

        var canReturn = lifecycle.PickerCanReturn && wadContent.IsLoaded;
        var props = new AppGamePickerProps(
            groups,
            rows,
            mods,
            modsLocation,
            userPaths.GameDataDirectory,
            FilterThreshold,
            () => state.Filter,
            SetFilter,
            MatchesFilter,
            HasVisibleInGroup,
            () => state.KeyboardIndex,
            () => state.KeyboardIndex = -1,
            wad => state.PendingLaunch = wad,
            wad => IsPwadEnabled(wad.FullPath),
            TogglePwad,
            OpenGameDataFolder,
            OpenSettings,
            CancelOrQuit,
            canReturn ? "Back" : "Quit");
        handle = menu.Create(ui.Default.Root, props);
    }

    private void OpenSettings()
    {
        state.ShowSettings = true;
        RebuildUi();
    }

    private void CloseSettings()
    {
        state.ShowSettings = false;
        RebuildUi();
    }

    private bool IsSettingsOverlayBusy()
    {
        if (settingsHandle == null)
            return false;

        if (settingsHandle.Popup.IsOpen)
            return true;

        foreach (var field in settingsHandle.EditableFields)
        {
            if (field.IsAlive && field.IsFocusedR)
                return true;
        }

        return false;
    }

    private void SetFilter(string next)
    {
        if (string.Equals(state.Filter, next, StringComparison.Ordinal))
            return;

        state.Filter = next;
        state.KeyboardIndex = -1;
        handle?.ListScroll.Reset();
    }

    private bool HasVisibleInGroup(int groupIndex)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].GroupIndex == groupIndex && MatchesFilter(rows[i]))
                return true;
        }

        return false;
    }

    private bool MatchesFilter(AppGamePickerRow row)
    {
        if (string.IsNullOrWhiteSpace(state.Filter))
            return true;

        var query = state.Filter.Trim();
        return row.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || row.Wad.FileName.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private void TogglePwad(AppDiscoveredWad wad)
    {
        var idx = FindEnabledPwad(wad.FullPath);

        if (idx >= 0)
            enabledPwads.RemoveAt(idx);
        else enabledPwads.Add(wad.FullPath);
    }

    private void LaunchWad(AppDiscoveredWad wad)
    {
        List<string> selectedPwads = [];

        foreach (var mod in mods)
        {
            if (IsPwadEnabled(mod.Wad.FullPath))
                selectedPwads.Add(mod.Wad.FullPath);
        }

        lifecycle.LoadIwadForSession(wad.FullPath, selectedPwads);
        start.EnterGame();
    }

    private void CancelOrQuit()
    {
        if (lifecycle.PickerCanReturn && wadContent.IsLoaded)
            lifecycle.ShowDemoScreen();
        else screen.Close();
    }

    private void OpenGameDataFolder()
    {
        userPaths.EnsureCreated();
        Directory.CreateDirectory(userPaths.GameDataDirectory);
        AppGamePickerCatalog.OpenDirectory(userPaths.GameDataDirectory);
    }

    private void DestroyPanel()
    {
        if (handle != null && handle.Root.IsAlive)
            NodesRemove(ui.Default.Root, handle.Root);

        if (settingsHandle != null && settingsHandle.Root.IsAlive)
            NodesRemove(ui.Default.Root, settingsHandle.Root);

        handle = null;
        settingsHandle = null;
    }

    private bool IsPwadEnabled(string fullPath) => FindEnabledPwad(fullPath) >= 0;

    private int FindEnabledPwad(string fullPath)
    {
        for (var i = 0; i < enabledPwads.Count; i++)
        {
            if (string.Equals(enabledPwads[i], fullPath, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private struct PickerUiState
    {
        public int KeyboardIndex;
        public double PollTimer;
        public string Filter;
        public AppDiscoveredWad? PendingLaunch;
        public bool ShowSettings;
    }
}

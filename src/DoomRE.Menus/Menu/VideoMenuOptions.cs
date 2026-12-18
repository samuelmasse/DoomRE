namespace DoomRE;

/// <summary>Shared row metadata, value formatting, refresh-aware presets, and inline FPS input for the Video &amp; Gameplay menu.</summary>
public static class VideoMenuOptions
{
    /// <summary>Total selectable row count on the Video &amp; Gameplay page.</summary>
    public const int RowCount = 10;
    /// <summary>Row index of the foreground FPS cap option.</summary>
    public const int FpsRowIndex = 5;
    /// <summary>Row index of the background FPS cap option.</summary>
    public const int BgFpsRowIndex = 6;
    /// <summary>Maximum allowed numeric FPS cap value.</summary>
    public const int MaxFpsCap = 1000;
    /// <summary>Maximum digits allowed during inline FPS text editing.</summary>
    public const int MaxFpsDigits = 4;
    /// <summary>Logical Y coordinate of the page header in 320x200 menu space.</summary>
    public const int HeaderY = 10;
    /// <summary>Logical Y coordinate of row 0 in 320x200 menu space.</summary>
    public const int StartY = 26;
    /// <summary>Vertical spacing between rows in logical menu pixels.</summary>
    public const int RowPitch = 12;
    /// <summary>Logical Y coordinate of the bottom interaction hint.</summary>
    public const int HintY = 152;
    /// <summary>Logical X coordinate of the left label column.</summary>
    public const int LeftX = 46;
    /// <summary>Logical X coordinate of the right value column.</summary>
    public const int RightX = 176;

    /// <summary>Internal 3D rendering scale percentage presets.</summary>
    public static readonly int[] RenderScalePresets = [25, 50, 67, 75, 85, 100, 125, 150, 200];
    /// <summary>Base foreground FPS cap presets (0 disables capping; monitor refresh entries are merged dynamically).</summary>
    public static readonly int[] BaseFpsPresets = [0, 60, 120, 144, 165, 240, 360];
    /// <summary>Unfocused background FPS cap presets (0 matches foreground).</summary>
    public static readonly int[] BackgroundFpsPresets = [30, 15, 60, 0];

    private static readonly InputActionId FullscreenActionId = new("Engine", "ToggleFullscreen");
    private static readonly InputActionId VSyncActionId = new("Engine", "ToggleVSync");

    /// <summary>Returns the live label for row <paramref name="row"/> reflecting active shortcut bindings.</summary>
    public static string GetRowLabel(int row, AppControls controls) => row switch
    {
        0 => controls.FormatLabeledShortcut("RENDERER", controls.ToggleRenderer.Id),
        1 => "RENDER SCALE",
        2 => controls.FormatLabeledShortcut("DISPLAY", FullscreenActionId),
        3 => "MONITOR",
        4 => controls.FormatLabeledShortcut("VSYNC", VSyncActionId),
        5 => "FPS LIMIT",
        6 => "BG FPS LIMIT",
        7 => "ALWAYS RUN",
        8 => "GAMMA",
        _ => controls.FormatLabeledShortcut("SWITCH GAME", controls.SwitchGame.Id),
    };

    /// <summary>Formats the live value shown in the right column for row <paramref name="row"/>.</summary>
    public static string GetRowValue(
        int row,
        AppUserSettings settings,
        RootScreen screen,
        List<MonitorInfo> monitorScratch) => row switch
        {
            0 => settings.RenderMode == DoomRenderMode.Modern ? "MODERN" : "CLASSIC",
            1 => $"{settings.RenderScale.ToString(CultureInfo.InvariantCulture)}%",
            2 => screen.IsFullscreen ? "BORDERLESS" : "WINDOWED",
            3 => FormatMonitor(screen, monitorScratch),
            4 => FormatVSync(screen.VSyncMode),
            5 => FormatFpsLimit(screen.MaxFps),
            6 => FormatFpsLimit(screen.BackgroundMaxFps),
            7 => settings.AlwaysRun ? "ON" : "OFF",
            8 => settings.GammaLevel.ToString(CultureInfo.InvariantCulture),
            _ => string.Empty,
        };

    /// <summary>Returns the optional footer hint for the active row or FPS edit state.</summary>
    public static string GetFooterHint(in ClassicMenuState state, AppControls controls)
    {
        if (state.InputMode == ClassicMenuInputMode.EditingFps)
            return "TYPE FPS (0=UNCAPPED)  ENTER: OK";

        if (state.Cursor is FpsRowIndex or BgFpsRowIndex)
        {
            var confirm = controls.FormatUpperPrompt(controls.MenuConfirm.Id, "ENTER");
            return $"{confirm}: TYPE EXACT  LEFT/RIGHT: STEP";
        }

        return string.Empty;
    }

    /// <summary>Returns the active monitor refresh rate in Hz, or 0 when unavailable.</summary>
    public static int GetActiveRefreshRate(RootScreen screen, List<MonitorInfo> monitorScratch)
    {
        screen.GetMonitors(monitorScratch);
        return monitorScratch.Count > 0
            ? monitorScratch[Math.Clamp(screen.MonitorIndex, 0, monitorScratch.Count - 1)].RefreshRate
            : 0;
    }

    /// <summary>Computes the recommended VRR/high-refresh FPS cap (<c>Refresh - 3</c>) when refresh rate is at least 90 Hz, else 0.</summary>
    public static int GetOptimalRefreshCap(int refreshRate) => refreshRate >= 90 ? Math.Max(60, refreshRate - 3) : 0;

    /// <summary>Cycles the active display index across connected monitors when more than one display exists.</summary>
    public static bool CycleMonitor(RootScreen screen, List<MonitorInfo> monitorScratch, int dir)
    {
        screen.GetMonitors(monitorScratch);

        if (monitorScratch.Count <= 1)
            return false;

        var count = monitorScratch.Count;
        screen.MonitorIndex = (Math.Clamp(screen.MonitorIndex, 0, count - 1) + dir + count) % count;
        return true;
    }

    /// <summary>Toggles presentation synchronization between <see cref="VSyncMode.Off"/> and <see cref="VSyncMode.On"/>.</summary>
    public static void CycleVSync(RootScreen screen, int dir) =>
        screen.VSyncMode = screen.VSyncMode == VSyncMode.Off ? VSyncMode.On : VSyncMode.Off;

    /// <summary>Steps foreground FPS through dynamic refresh-aware presets (including <c>Refresh - 3</c> and <c>Refresh</c>).</summary>
    public static int StepForegroundFps(int current, RootScreen screen, List<MonitorInfo> monitorScratch, int dir, bool fineStep)
    {
        if (fineStep)
            return WindowScreen.StepFpsCap(current, dir, WindowScreen.MinMaxFps, MaxFpsCap);

        var refresh = GetActiveRefreshRate(screen, monitorScratch);
        Span<int> presets = stackalloc int[BaseFpsPresets.Length + 2];
        var count = BuildSortedFpsPresets(refresh, presets);
        return StepSortedPreset(current, presets[..count], dir);
    }

    /// <summary>Steps background FPS through presets or exact ±1 increments when <paramref name="fineStep"/> is set.</summary>
    public static int StepBackgroundFps(int current, int dir, bool fineStep) =>
        fineStep
            ? WindowScreen.StepFpsCap(current, dir, WindowScreen.MinBackgroundMaxFps, MaxFpsCap)
            : CyclePreset(current, BackgroundFpsPresets, dir);

    /// <summary>Steps render scale through standard presets or ±5% increments when <paramref name="fineStep"/> is set.</summary>
    public static int StepRenderScale(int current, int dir, bool fineStep) =>
        fineStep
            ? Math.Clamp(current + dir * 5, AppUserSettings.MinRenderScale, AppUserSettings.MaxRenderScale)
            : StepSortedPreset(current, RenderScalePresets, dir);

    /// <summary>Parses a typed FPS string into a clamped integer cap (<c>0</c> = uncapped).</summary>
    public static int ParseFpsText(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, 0, MaxFpsCap)
            : 0;

    /// <summary>Builds a sorted deduplicated list of foreground FPS presets incorporating <paramref name="refreshRate"/>.</summary>
    public static int BuildSortedFpsPresets(int refreshRate, Span<int> dest)
    {
        var count = 0;

        for (var i = 0; i < BaseFpsPresets.Length; i++)
            InsertUnique(dest, ref count, BaseFpsPresets[i]);

        if (refreshRate >= 60)
            InsertUnique(dest, ref count, refreshRate);

        var optimal = GetOptimalRefreshCap(refreshRate);

        if (optimal > 0)
            InsertUnique(dest, ref count, optimal);

        dest[..count].Sort();
        return count;
    }

    private static void InsertUnique(Span<int> dest, ref int count, int value)
    {
        for (var i = 0; i < count; i++)
        {
            if (dest[i] == value)
                return;
        }

        if (count < dest.Length)
            dest[count++] = value;
    }

    private static int StepSortedPreset(int current, ReadOnlySpan<int> sorted, int dir)
    {
        var idx = sorted.IndexOf(current);

        if (idx >= 0)
            return sorted[(idx + dir + sorted.Length) % sorted.Length];

        if (dir > 0)
        {
            for (var i = 0; i < sorted.Length; i++)
            {
                if (sorted[i] > current)
                    return sorted[i];
            }

            return sorted[0];
        }

        for (var i = sorted.Length - 1; i >= 0; i--)
        {
            if (sorted[i] < current)
                return sorted[i];
        }

        return sorted[^1];
    }

    private static int CyclePreset(int current, ReadOnlySpan<int> presets, int dir)
    {
        var idx = presets.IndexOf(current);
        return idx >= 0 ? presets[(idx + dir + presets.Length) % presets.Length] : presets[0];
    }

    private static string FormatVSync(VSyncMode mode) => mode == VSyncMode.On ? "ON" : "OFF";

    private static string FormatFpsLimit(int fps) =>
        fps <= 0 ? "UNCAPPED" : $"{fps.ToString(CultureInfo.InvariantCulture)} FPS";

    private static string FormatMonitor(RootScreen screen, List<MonitorInfo> monitorScratch)
    {
        screen.GetMonitors(monitorScratch);

        if (monitorScratch.Count == 0)
            return "1";

        var idx = Math.Clamp(screen.MonitorIndex, 0, monitorScratch.Count - 1);
        var m = monitorScratch[idx];

        if (monitorScratch.Count == 1)
            return $"1 ({m.Size.X}X{m.Size.Y})";

        var cleanName = SanitizeDoomFont(m.Name, 9);
        return cleanName.Length > 0
            ? $"{idx + 1}/{monitorScratch.Count} {cleanName}"
            : $"{idx + 1}/{monitorScratch.Count} ({m.Size.X}X{m.Size.Y})";
    }

    private static string SanitizeDoomFont(string text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        Span<char> buffer = stackalloc char[Math.Min(text.Length, maxLength)];
        var len = 0;

        for (var i = 0; i < text.Length && len < buffer.Length; i++)
        {
            var upper = char.ToUpperInvariant(text[i]);
            buffer[len++] = upper is >= ' ' and <= '_' ? upper : ' ';
        }

        return new string(buffer[..len]).Trim();
    }
}

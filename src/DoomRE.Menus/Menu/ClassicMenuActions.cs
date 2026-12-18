namespace DoomRE;

/// <summary>Executes classic DOOM menu activations, option sliders, game launches, and IWAD switches.</summary>
[App]
public class ClassicMenuActions(
    RootScreen screen,
    AppWadContent wadContent,
    AppUserSettings settings,
    AppControlsMenuAdapter controlsMenu,
    AppSettingsStore settingsStore,
    AppPatchCache patches,
    AppAudio audio,
    AppWorldLifecycle lifecycle)
{
    private readonly List<MonitorInfo> monitorScratch = [];

    /// <summary>Returns the selectable row count for the active <paramref name="page"/>.</summary>
    public int GetItemCount(ClassicMenuKind page) => page switch
    {
        ClassicMenuKind.Main => 6,
        ClassicMenuKind.Episode => wadContent.Identity.Mode == DoomGameMode.Retail ? 4 : 3,
        ClassicMenuKind.Skill => 5,
        ClassicMenuKind.Options => 7,
        ClassicMenuKind.Sound => 3,
        ClassicMenuKind.VideoGameplay => VideoMenuOptions.RowCount,
        ClassicMenuKind.Controls => AppControlsMenuAdapter.RowCount + 1,
        ClassicMenuKind.Load or ClassicMenuKind.Save => AppSavePaths.SlotCount,
        _ => 1,
    };

    /// <summary>Adjusts the active option or volume slider by <paramref name="dir"/> (-1 or +1).</summary>
    public bool AdjustSlider(in ClassicMenuState state, int dir, bool fineStep)
    {
        if (state.Page == ClassicMenuKind.Options)
        {
            switch (state.Cursor)
            {
                case 1: settings.ShowMessages = !settings.ShowMessages; return true;
                case 2: settings.ScreenBlocks += dir; return true;
                case 3: settings.MouseSensitivity += dir; return true;
                default: return false;
            }
        }

        if (state.Page == ClassicMenuKind.VideoGameplay)
        {
            switch (state.Cursor)
            {
                case 0: ToggleRenderMode(); return true;
                case 1:
                    settings.RenderScale = VideoMenuOptions.StepRenderScale(settings.RenderScale, dir, fineStep);
                    settingsStore.Save();
                    return true;
                case 2: screen.ToggleFullscreen(); return true;
                case 3: return VideoMenuOptions.CycleMonitor(screen, monitorScratch, dir);
                case 4: VideoMenuOptions.CycleVSync(screen, dir); return true;
                case 5:
                    screen.MaxFps = VideoMenuOptions.StepForegroundFps(screen.MaxFps, screen, monitorScratch, dir, fineStep);
                    return true;
                case 6:
                    screen.BackgroundMaxFps = VideoMenuOptions.StepBackgroundFps(screen.BackgroundMaxFps, dir, fineStep);
                    return true;
                case 7: settings.AlwaysRun = !settings.AlwaysRun; settingsStore.Save(); return true;
                case 8:
                    settings.GammaLevel = Math.Clamp(settings.GammaLevel + dir, 0, AppUserSettings.MaxGammaLevel);
                    settingsStore.Save();
                    return true;
                default: return false;
            }
        }

        if (state.Page == ClassicMenuKind.Sound)
        {
            if (state.Cursor == 0)
                settings.SfxVolume += dir;
            else if (state.Cursor == 1)
                settings.MusicVolume += dir;
            else CycleMusicMode(dir);

            return true;
        }

        return false;
    }

    /// <summary>Returns to the parent menu page or closes the menu, persisting settings when leaving options.</summary>
    public void GoBack(ref ClassicMenuState state)
    {
        if (state.Page is ClassicMenuKind.Options or ClassicMenuKind.Sound or ClassicMenuKind.VideoGameplay or ClassicMenuKind.Controls)
            settingsStore.Save();

        switch (state.Page)
        {
            case ClassicMenuKind.Main:
                state.Open = false;
                break;
            case ClassicMenuKind.Skill:
                state.Page = wadContent.Identity.Mode == DoomGameMode.Commercial ? ClassicMenuKind.Main : ClassicMenuKind.Episode;
                state.Cursor = 0;
                break;
            case ClassicMenuKind.Sound:
                state.Page = ClassicMenuKind.Options;
                state.Cursor = 4;
                break;
            case ClassicMenuKind.VideoGameplay:
                state.Page = ClassicMenuKind.Options;
                state.Cursor = 5;
                break;
            case ClassicMenuKind.Controls:
                state.Page = ClassicMenuKind.Options;
                state.Cursor = 6;
                break;
            case ClassicMenuKind.ConfirmEndGame:
                state.Page = ClassicMenuKind.Options;
                state.Cursor = 0;
                break;
            case ClassicMenuKind.ConfirmNightmare:
                state.Page = ClassicMenuKind.Skill;
                state.Cursor = 4;
                break;
            default:
                state.Page = ClassicMenuKind.Main;
                state.Cursor = 0;
                break;
        }
    }

    /// <summary>Advances the Read This! help screen or exits it when on the final page.</summary>
    public void AdvanceReadThis(ref ClassicMenuState state)
    {
        if (state.Selection.ReadThisPage == 0 && wadContent.Identity.Mode != DoomGameMode.Commercial && patches.TryGet("HELP2") != null)
            state.Selection.ReadThisPage = 1;
        else GoBack(ref state);
    }

    /// <summary>Activates the highlighted item on the current menu page.</summary>
    public void ActivateCurrent(
        ref ClassicMenuState state,
        bool inGame,
        Action<int>? onLoadSlot,
        Action<int> onBeginSaveEdit,
        Action<int> onBeginFpsEdit)
    {
        switch (state.Page)
        {
            case ClassicMenuKind.Main: ActivateMain(ref state, inGame); break;
            case ClassicMenuKind.Episode:
                state.Selection.Episode = state.Cursor + 1;
                state.Page = ClassicMenuKind.Skill;
                state.Cursor = (int)DoomSkill.Medium;
                break;
            case ClassicMenuKind.Skill:
                if (state.Cursor == (int)DoomSkill.Nightmare)
                    state.Page = ClassicMenuKind.ConfirmNightmare;
                else LaunchSelectedGame(ref state, (DoomSkill)state.Cursor);
                break;
            case ClassicMenuKind.Options: ActivateOptions(ref state, inGame); break;
            case ClassicMenuKind.Sound:
                if (state.Cursor == 2)
                    CycleMusicMode(1);
                break;
            case ClassicMenuKind.VideoGameplay: ActivateVideoGameplay(ref state, onBeginFpsEdit); break;
            case ClassicMenuKind.Controls: ActivateControls(ref state); break;
            case ClassicMenuKind.Load:
                onLoadSlot?.Invoke(state.Cursor);
                state.Open = false;
                break;
            case ClassicMenuKind.Save:
                if (inGame)
                    onBeginSaveEdit(state.Cursor);
                break;
        }
    }

    /// <summary>Toggles instantaneously between Classic 320x200 and Modern full-resolution rendering.</summary>
    public void ToggleRenderMode()
    {
        settings.RenderMode = settings.RenderMode == DoomRenderMode.Classic
            ? DoomRenderMode.Modern
            : DoomRenderMode.Classic;
        settingsStore.Save();
        audio.RefreshActiveMusic();
    }

    /// <summary>Cycles the soundtrack source preference and immediately switches the active track if needed.</summary>
    public void CycleMusicMode(int dir)
    {
        settings.MusicMode = (DoomMusicMode)(((int)settings.MusicMode + dir + 4) % 4);
        settingsStore.Save();
        audio.RefreshActiveMusic();
    }

    /// <summary>Sets an option or sound slider directly to <paramref name="value"/> (used by mouse dragging in modern UI).</summary>
    public void SetSliderValue(ClassicMenuKind page, int cursor, int value)
    {
        if (page == ClassicMenuKind.Options)
        {
            if (cursor == 2)
                settings.ScreenBlocks = AppUserSettings.MinScreenBlocks + value;
            else if (cursor == 3)
                settings.MouseSensitivity = value;
        }
        else if (page == ClassicMenuKind.Sound)
        {
            if (cursor == 0)
                settings.SfxVolume = value;
            else if (cursor == 1)
                settings.MusicVolume = value;
        }

        settingsStore.Save();
    }

    /// <summary>Starts a new game using the selected episode and <paramref name="skill"/>.</summary>
    public void LaunchSelectedGame(ref ClassicMenuState state, DoomSkill skill)
    {
        state.Selection.Skill = (int)skill;
        state.Open = false;
        lifecycle.StartNewGame(skill, state.Selection.Episode, 1);
    }

    private void ActivateMain(ref ClassicMenuState state, bool inGame)
    {
        switch (state.Cursor)
        {
            case 0:
                if (wadContent.Identity.Mode == DoomGameMode.Commercial)
                {
                    state.Selection.Episode = 1;
                    state.Page = ClassicMenuKind.Skill;
                    state.Cursor = (int)DoomSkill.Medium;
                }
                else
                {
                    state.Page = ClassicMenuKind.Episode;
                    state.Cursor = 0;
                }
                break;
            case 1: state.Page = ClassicMenuKind.Options; state.Cursor = 0; break;
            case 2: state.Page = ClassicMenuKind.Load; state.Cursor = 0; break;
            case 3:
                if (inGame)
                {
                    state.Page = ClassicMenuKind.Save;
                    state.Cursor = 0;
                }
                break;
            case 4: state.Page = ClassicMenuKind.ReadThis; state.Selection.ReadThisPage = 0; break;
            case 5: state.Page = ClassicMenuKind.ConfirmQuit; state.Selection.QuitIndex++; break;
        }
    }

    private void ActivateOptions(ref ClassicMenuState state, bool inGame)
    {
        switch (state.Cursor)
        {
            case 0:
                if (inGame)
                    state.Page = ClassicMenuKind.ConfirmEndGame;
                else audio.PlayGlobalSfx("DSOOF", 64);
                break;
            case 1: settings.ShowMessages = !settings.ShowMessages; settingsStore.Save(); break;
            case 4: state.Page = ClassicMenuKind.Sound; state.Cursor = 0; break;
            case 5: state.Page = ClassicMenuKind.VideoGameplay; state.Cursor = 0; break;
            case 6: state.Page = ClassicMenuKind.Controls; state.Cursor = 0; break;
        }
    }

    private void ActivateVideoGameplay(ref ClassicMenuState state, Action<int> onBeginFpsEdit)
    {
        switch (state.Cursor)
        {
            case 0: ToggleRenderMode(); break;
            case 1:
                settings.RenderScale = VideoMenuOptions.StepRenderScale(settings.RenderScale, 1, false);
                settingsStore.Save();
                break;
            case 2: screen.ToggleFullscreen(); break;
            case 3: VideoMenuOptions.CycleMonitor(screen, monitorScratch, 1); break;
            case 4: VideoMenuOptions.CycleVSync(screen, 1); break;
            case 5: onBeginFpsEdit(VideoMenuOptions.FpsRowIndex); break;
            case 6: onBeginFpsEdit(VideoMenuOptions.BgFpsRowIndex); break;
            case 7: settings.AlwaysRun = !settings.AlwaysRun; settingsStore.Save(); break;
            case 8:
                settings.GammaLevel = (settings.GammaLevel + 1) % (AppUserSettings.MaxGammaLevel + 1);
                settingsStore.Save();
                break;
            case 9:
                state.Open = false;
                lifecycle.ShowGamePicker(true);
                break;
        }
    }

    private void ActivateControls(ref ClassicMenuState state)
    {
        if (state.Cursor == AppControlsMenuAdapter.RowCount)
        {
            controlsMenu.ResetDefaults();
            return;
        }

        state.InputMode = ClassicMenuInputMode.CapturingKey;
        controlsMenu.BeginCapture(state.Cursor);
    }
}

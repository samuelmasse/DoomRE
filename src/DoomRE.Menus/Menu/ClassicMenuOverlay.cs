namespace DoomRE;

/// <summary>Authentic WAD-patch DOOM menu overlay (<c>m_menu.c</c>) drawn over title screen or paused gameplay.</summary>
[App]
public class ClassicMenuOverlay(
    RootKeyboard keyboard,
    RootScreen screen,
    RootPerf perf,
    AppUserSettings settings,
    AppControlsMenuAdapter controlsMenu,
    AppSettingsStore settingsStore,
    AppScreenWipe screenWipe,
    AppAudio audio,
    AppWorldLifecycle lifecycle,
    ClassicMenuActions actions,
    ClassicMenuRenderer renderer)
{
    private const int MaxSaveDescLength = 24;

    private Action<int, string?>? onSaveSlot;
    private Action<int>? onLoadSlot;
    private Func<int, string>? getSlotLabel;
    private string saveEditText = "";
    private string fpsEditText = "";
    private ClassicMenuState state = new() { Selection = new() { Episode = 1, Skill = (int)DoomSkill.Medium } };
    private InputContextLease menuLease;
    private InputContextLease textEntryLease;
    private bool inGameContext;
    private bool pendingRenderToggleNotice;

    /// <summary>Gets whether the menu overlay is currently open.</summary>
    public bool IsOpen => state.Open;
    /// <summary>Gets a read-only reference to the live menu state shared with custom modern UI.</summary>
    public ref readonly ClassicMenuState State => ref state;
    /// <summary>Gets the active inline save-slot description edit text.</summary>
    public string SaveEditText => saveEditText;
    /// <summary>Gets the active inline numeric FPS cap edit text.</summary>
    public string FpsEditText => fpsEditText;
    /// <summary>Gets whether the menu was opened during active gameplay (enables Save / End Game).</summary>
    public bool InGameContext => inGameContext;

    /// <summary>Reads the display label for save slot <paramref name="slotIndex"/> (0..5).</summary>
    public string GetSlotLabel(int slotIndex) => getSlotLabel != null ? getSlotLabel(slotIndex) : "EMPTY SLOT";

    /// <summary>Consumes a pending HUD notification when the user toggles Classic/Modern rendering.</summary>
    public bool TryConsumeRenderToggleNotice()
    {
        if (!pendingRenderToggleNotice)
            return false;

        pendingRenderToggleNotice = false;
        return true;
    }

    /// <summary>Moves the active menu cursor to <paramref name="rowIndex"/> (for modern mouse hover).</summary>
    public void HoverRow(int rowIndex)
    {
        if (!state.Open || state.InputMode != ClassicMenuInputMode.Normal)
            return;

        state.Cursor = Math.Clamp(rowIndex, 0, Math.Max(0, actions.GetItemCount(state.Page) - 1));
    }

    /// <summary>Activates menu row <paramref name="rowIndex"/> via pointer click in modern UI.</summary>
    public void ClickRow(int rowIndex)
    {
        if (!state.Open || state.InputMode != ClassicMenuInputMode.Normal)
            return;

        if (state.Page == ClassicMenuKind.ReadThis)
        {
            audio.PlayGlobalSfx("DSPISTOL", 64);
            actions.AdvanceReadThis(ref state);
            SyncLeases();
            return;
        }

        HoverRow(rowIndex);
        audio.PlayGlobalSfx("DSPISTOL", 64);
        actions.ActivateCurrent(ref state, inGameContext, onLoadSlot, BeginSaveSlotEdit, BeginFpsEdit);
        SyncLeases();
    }

    /// <summary>Sets a slider value directly from pointer input on the current page.</summary>
    public void SetSliderFromUi(int rowIndex, int value)
    {
        if (!state.Open || state.InputMode != ClassicMenuInputMode.Normal)
            return;

        HoverRow(rowIndex);
        actions.SetSliderValue(state.Page, rowIndex, value);
        audio.PlayGlobalSfx("DSSTNMOV", 64);
    }

    /// <summary>Confirms or cancels an active modal confirmation dialog via modern UI buttons.</summary>
    public void ResolveConfirm(bool confirmed)
    {
        if (!state.Open)
            return;

        if (confirmed)
            ConfirmDialog();
        else actions.GoBack(ref state);

        SyncLeases();
    }

    /// <summary>Binds save/load slot callbacks supplied by the world save subsystem.</summary>
    public void BindSaveHandlers(Action<int, string?> saveSlot, Action<int> loadSlot, Func<int, string> slotLabel)
    {
        onSaveSlot = saveSlot;
        onLoadSlot = loadSlot;
        getSlotLabel = slotLabel;
    }

    /// <summary>Opens the main DOOM menu.</summary>
    public void Open()
    {
        state.Open = true;
        state.Page = ClassicMenuKind.Main;
        state.Cursor = 0;
        state.InputMode = ClassicMenuInputMode.Normal;
        SyncLeases();
    }

    /// <summary>Closes the menu overlay and resumes gameplay.</summary>
    public void Close()
    {
        state.Open = false;
        state.InputMode = ClassicMenuInputMode.Normal;
        controlsMenu.CancelCapture();
        SyncLeases();
    }

    /// <summary>Advances the spinning skull timer at 35 Hz.</summary>
    public void Tick() => state.SkullTics++;

    /// <summary>Processes menu toggle, quick shortcuts, and menu navigation. Returns true when input was consumed.</summary>
    public bool HandleInput(bool inGame)
    {
        inGameContext = inGame;

        if (perf.IsCapturingInput)
        {
            SyncLeases();
            return true;
        }

        if (state.Open && HandleModalCaptureInput())
        {
            SyncLeases();
            return true;
        }

        var controls = controlsMenu.Controls;

        if (HandleGlobalFunctionKeys(inGame, controls))
        {
            SyncLeases();
            return true;
        }

        if (!state.Open)
        {
            if (controls.ToggleMenu.WasPressed)
            {
                Open();
                audio.PlayGlobalSfx("DSSWTCHN", 64);
                return true;
            }

            SyncLeases();
            return false;
        }

        if (state.Page is ClassicMenuKind.ConfirmQuit or ClassicMenuKind.ConfirmNightmare or ClassicMenuKind.ConfirmEndGame)
        {
            HandleConfirmInput(controls);
            SyncLeases();
            return true;
        }

        if (controls.MenuBack.WasPressed)
        {
            actions.GoBack(ref state);
            audio.PlayGlobalSfx("DSSWTCHX", 64);
            SyncLeases();
            return true;
        }

        if (state.Page == ClassicMenuKind.ReadThis)
        {
            if (controls.MenuConfirm.WasPressed)
                actions.AdvanceReadThis(ref state);

            SyncLeases();
            return true;
        }

        HandleListNavigation(inGame, controls);
        SyncLeases();
        return true;
    }

    /// <summary>Draws the active menu page, patches, sliders, and animated skull onto <see cref="AppFrameBuffer"/>.</summary>
    public void Draw() => renderer.Draw(state, getSlotLabel, saveEditText, fpsEditText);

    private bool HandleModalCaptureInput()
    {
        if (state.InputMode == ClassicMenuInputMode.EditingSave) { HandleSaveTextInput(); return true; }
        if (state.InputMode == ClassicMenuInputMode.CapturingKey) { HandleKeyCaptureInput(); return true; }
        if (state.InputMode == ClassicMenuInputMode.EditingFps) { HandleFpsTextInput(); return true; }
        return false;
    }

    private void HandleListNavigation(bool inGame, AppControls controls)
    {
        var count = actions.GetItemCount(state.Page);
        var fineStep = controls.MenuFineAdjust.IsDown;
        var step = controls.MenuNavigate.DigitalStep;

        if (step.Y > 0)
        {
            state.Cursor = (state.Cursor + 1) % count;
            audio.PlayGlobalSfx("DSPSTOP", 64);
        }
        else if (step.Y < 0)
        {
            state.Cursor = (state.Cursor + count - 1) % count;
            audio.PlayGlobalSfx("DSPSTOP", 64);
        }

        if (step.X < 0 && actions.AdjustSlider(state, -1, fineStep))
            audio.PlayGlobalSfx("DSSTNMOV", 64);
        else if (step.X > 0 && actions.AdjustSlider(state, 1, fineStep))
            audio.PlayGlobalSfx("DSSTNMOV", 64);

        if (state.Page == ClassicMenuKind.Controls
            && state.Cursor < AppControlsMenuAdapter.RowCount
            && controls.MenuClearBinding.WasPressed
            && controlsMenu.ClearRow(state.Cursor))
        {
            audio.PlayGlobalSfx("DSSWTCHX", 64);
            return;
        }

        if (controls.MenuConfirm.WasPressed)
        {
            audio.PlayGlobalSfx("DSPISTOL", 64);
            actions.ActivateCurrent(ref state, inGame, onLoadSlot, BeginSaveSlotEdit, BeginFpsEdit);
        }
    }

    private void HandleSaveTextInput()
    {
        if (EditTextBuffer(ref saveEditText, MaxSaveDescLength, false, out var committed) && committed)
        {
            onSaveSlot?.Invoke(state.Cursor, saveEditText);
            state.Open = false;
        }
    }

    private void HandleKeyCaptureInput()
    {
        if (!controlsMenu.PollCapture(state.Cursor, out var bound))
            return;

        state.InputMode = ClassicMenuInputMode.Normal;
        audio.PlayGlobalSfx(bound ? "DSPISTOL" : "DSSWTCHX", 64);
    }

    private bool HandleGlobalFunctionKeys(bool inGame, AppControls controls)
    {
        if (controls.QuickHelp.WasPressed) OpenPage(ClassicMenuKind.ReadThis, 0);
        else if (controls.QuickSaveMenu.WasPressed && inGame) OpenPage(ClassicMenuKind.Save, 0);
        else if (controls.QuickLoadMenu.WasPressed) OpenPage(ClassicMenuKind.Load, 0);
        else if (controls.QuickSoundMenu.WasPressed) OpenPage(ClassicMenuKind.Sound, 0);
        else if (controls.ToggleRenderer.WasPressed)
        {
            actions.ToggleRenderMode();
            screenWipe.Cancel();
            pendingRenderToggleNotice = true;
            audio.PlayGlobalSfx("DSSWTCHN", 64);
        }
        else if (controls.SwitchGame.WasPressed) { Close(); lifecycle.ShowGamePicker(true); return true; }
        else if (controls.ToggleMessages.WasPressed) { settings.ShowMessages = !settings.ShowMessages; settingsStore.Save(); }
        else if (controls.QuickQuit.WasPressed) { OpenPage(ClassicMenuKind.ConfirmQuit, 0); state.Selection.QuitIndex++; }

        return false;
    }

    private void OpenPage(ClassicMenuKind page, int cursor)
    {
        state.Open = true;
        state.Page = page;
        state.Cursor = cursor;
        state.Selection.ReadThisPage = 0;
        SyncLeases();
    }

    private void HandleConfirmInput(AppControls controls)
    {
        if (controls.MenuConfirmYes.WasPressed || controls.MenuConfirm.WasPressed)
            ConfirmDialog();
        else if (controls.MenuConfirmNo.WasPressed || controls.MenuBack.WasPressed)
        {
            actions.GoBack(ref state);
            audio.PlayGlobalSfx("DSSWTCHX", 64);
        }
    }

    private void ConfirmDialog()
    {
        if (state.Page == ClassicMenuKind.ConfirmQuit) { Close(); lifecycle.ShowGamePicker(false); }
        else if (state.Page == ClassicMenuKind.ConfirmEndGame) { state.Open = false; lifecycle.ShowDemoScreen(); }
        else actions.LaunchSelectedGame(ref state, DoomSkill.Nightmare);
    }

    private void BeginSaveSlotEdit(int slotIndex)
    {
        var existing = getSlotLabel != null ? getSlotLabel(slotIndex) : "";
        saveEditText = string.Equals(existing, "EMPTY SLOT", StringComparison.OrdinalIgnoreCase)
            ? ""
            : existing[..Math.Min(existing.Length, MaxSaveDescLength)];
        state.InputMode = ClassicMenuInputMode.EditingSave;
    }

    private void BeginFpsEdit(int rowIndex)
    {
        var current = rowIndex == VideoMenuOptions.FpsRowIndex ? screen.MaxFps : screen.BackgroundMaxFps;
        fpsEditText = current > 0 ? current.ToString(CultureInfo.InvariantCulture) : "";
        state.InputMode = ClassicMenuInputMode.EditingFps;
    }

    private void HandleFpsTextInput()
    {
        if (!EditTextBuffer(ref fpsEditText, VideoMenuOptions.MaxFpsDigits, true, out var committed) || !committed)
            return;

        var value = VideoMenuOptions.ParseFpsText(fpsEditText);

        if (state.Cursor == VideoMenuOptions.FpsRowIndex) screen.MaxFps = value;
        else screen.BackgroundMaxFps = value;
    }

    private bool EditTextBuffer(ref string buffer, int maxLen, bool digitsOnly, out bool committed)
    {
        committed = false;

        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            state.InputMode = ClassicMenuInputMode.Normal;
            audio.PlayGlobalSfx("DSSWTCHX", 64);
            return true;
        }

        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.KeypadEnter))
        {
            state.InputMode = ClassicMenuInputMode.Normal;
            audio.PlayGlobalSfx("DSPISTOL", 64);
            committed = true;
            return true;
        }

        if (keyboard.IsKeyPressedRepeated(Keys.Backspace) && buffer.Length > 0)
            buffer = buffer[..^1];

        foreach (var rune in keyboard.Text)
        {
            var ok = digitsOnly ? rune.Value is >= '0' and <= '9' : rune.Value is >= 32 and <= 126;

            if (ok && buffer.Length < maxLen)
                buffer += char.ToUpperInvariant((char)rune.Value);
        }

        return false;
    }

    private void SyncLeases()
    {
        var controls = controlsMenu.Controls;
        var wantMenu = state.Open;

        if (wantMenu && !menuLease.IsActive)
            menuLease = controls.MenuContext.Acquire();
        else if (!wantMenu && menuLease.IsActive)
            menuLease.Dispose();

        var wantText = state.Open && state.InputMode is ClassicMenuInputMode.EditingSave or ClassicMenuInputMode.EditingFps;

        if (wantText && !textEntryLease.IsActive)
            textEntryLease = controls.Actions.TextEntryContext.Acquire();
        else if (!wantText && textEntryLease.IsActive)
            textEntryLease.Dispose();
    }
}

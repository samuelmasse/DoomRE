namespace DoomRE;

/// <summary>Authentic WAD-patch DOOM menu overlay (<c>m_menu.c</c>) drawn over title screen or paused gameplay.</summary>
[App]
public class ClassicMenuOverlay(
    RootKeyboard keyboard,
    RootScreen screen,
    RootPerf perf,
    AppUserSettings settings,
    AppControlBindings bindings,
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

    /// <summary>Consumes a pending HUD notification when the user toggles Classic/Modern rendering via F5.</summary>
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
            return;
        }

        HoverRow(rowIndex);
        audio.PlayGlobalSfx("DSPISTOL", 64);
        actions.ActivateCurrent(ref state, inGameContext, onLoadSlot, BeginSaveSlotEdit, BeginFpsEdit);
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
    }

    /// <summary>Closes the menu overlay and resumes gameplay.</summary>
    public void Close()
    {
        state.Open = false;
        state.InputMode = ClassicMenuInputMode.Normal;
    }

    /// <summary>Advances the spinning skull timer at 35 Hz.</summary>
    public void Tick() => state.SkullTics++;

    /// <summary>Processes Escape, F1-F10 quick keys, and menu navigation. Returns true when input was consumed.</summary>
    public bool HandleInput(bool inGame)
    {
        inGameContext = inGame;

        if (perf.IsCapturingInput)
            return true;

        if (state.Open && HandleModalCaptureInput())
            return true;

        if (HandleGlobalFunctionKeys(inGame))
            return true;

        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            HandleEscapeKey();
            return true;
        }

        if (!state.Open)
            return false;

        if (state.Page is ClassicMenuKind.ConfirmQuit or ClassicMenuKind.ConfirmNightmare or ClassicMenuKind.ConfirmEndGame)
        {
            HandleConfirmInput();
            return true;
        }

        if (state.Page == ClassicMenuKind.ReadThis)
        {
            if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.Space))
                actions.AdvanceReadThis(ref state);

            return true;
        }

        HandleListNavigation(inGame);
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

    private void HandleEscapeKey()
    {
        if (!state.Open)
        {
            Open();
            audio.PlayGlobalSfx("DSSWTCHN", 64);
            return;
        }

        actions.GoBack(ref state);
        audio.PlayGlobalSfx("DSSWTCHX", 64);
    }

    private void HandleListNavigation(bool inGame)
    {
        var count = actions.GetItemCount(state.Page);
        var fineStep = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);

        if (keyboard.IsKeyPressed(Keys.Down) || keyboard.IsKeyPressed(Keys.S))
        {
            state.Cursor = (state.Cursor + 1) % count;
            audio.PlayGlobalSfx("DSPSTOP", 64);
        }

        if (keyboard.IsKeyPressed(Keys.Up) || keyboard.IsKeyPressed(Keys.W))
        {
            state.Cursor = (state.Cursor + count - 1) % count;
            audio.PlayGlobalSfx("DSPSTOP", 64);
        }

        if ((keyboard.IsKeyPressed(Keys.Left) || keyboard.IsKeyPressed(Keys.A)) && actions.AdjustSlider(state, -1, fineStep))
            audio.PlayGlobalSfx("DSSTNMOV", 64);

        if ((keyboard.IsKeyPressed(Keys.Right) || keyboard.IsKeyPressed(Keys.D)) && actions.AdjustSlider(state, 1, fineStep))
            audio.PlayGlobalSfx("DSSTNMOV", 64);

        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.Space))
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
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            state.InputMode = ClassicMenuInputMode.Normal;
            audio.PlayGlobalSfx("DSSWTCHX", 64);
            return;
        }

        foreach (var key in AppControlBindings.BindableKeys)
        {
            if (keyboard.IsKeyPressed(key))
            {
                bindings.Set((DoomControlAction)state.Cursor, key);
                settingsStore.Save();
                state.InputMode = ClassicMenuInputMode.Normal;
                audio.PlayGlobalSfx("DSPISTOL", 64);
                return;
            }
        }
    }

    private bool HandleGlobalFunctionKeys(bool inGame)
    {
        if (keyboard.IsKeyPressed(Keys.F1)) OpenPage(ClassicMenuKind.ReadThis, 0);
        else if (keyboard.IsKeyPressed(Keys.F2) && inGame) OpenPage(ClassicMenuKind.Save, 0);
        else if (keyboard.IsKeyPressed(Keys.F3)) OpenPage(ClassicMenuKind.Load, 0);
        else if (keyboard.IsKeyPressed(Keys.F4)) OpenPage(ClassicMenuKind.Sound, 0);
        else if (keyboard.IsKeyPressed(Keys.F5))
        {
            actions.ToggleRenderMode();
            screenWipe.Cancel();
            pendingRenderToggleNotice = true;
            audio.PlayGlobalSfx("DSSWTCHN", 64);
        }
        else if (keyboard.IsKeyPressed(Keys.F7)) { Close(); lifecycle.ShowGamePicker(true); return true; }
        else if (keyboard.IsKeyPressed(Keys.F8)) { settings.ShowMessages = !settings.ShowMessages; settingsStore.Save(); }
        else if (keyboard.IsKeyPressed(Keys.F10)) { OpenPage(ClassicMenuKind.ConfirmQuit, 0); state.Selection.QuitIndex++; }

        return false;
    }

    private void OpenPage(ClassicMenuKind page, int cursor) { state.Open = true; state.Page = page; state.Cursor = cursor; state.Selection.ReadThisPage = 0; }

    private void HandleConfirmInput()
    {
        if (keyboard.IsKeyPressed(Keys.Y) || keyboard.IsKeyPressed(Keys.Enter)) ConfirmDialog();
        else if (keyboard.IsKeyPressed(Keys.N) || keyboard.IsKeyPressed(Keys.Space)) actions.GoBack(ref state);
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

        if (keyboard.IsKeyPressed(Keys.Enter))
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
}

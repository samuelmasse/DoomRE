namespace DoomRE;

/// <summary>Registers all DoomRE input contexts, keyboard/mouse/gamepad bindings, and cached DOOM-font prompt labels.</summary>
[App]
public class AppControls(RootInputActions actions, RootInputPrompts prompts)
{
    private readonly InputContext[] contexts = DefineContexts(actions);
    private readonly DigitalAction[] digitals = DefineDigitals(actions);
    private readonly AxisAction[] axes = DefineAxes(actions);
    private readonly Vector2Action[] vectors = DefineVectors(actions);
    private readonly Dictionary<(InputActionId, PromptFormatKind, string), string> formattedCache = [];
    private PromptCacheKey cacheKey;

    /// <summary>Gets the underlying root input action registry.</summary>
    public RootInputActions Actions => actions;
    /// <summary>Gets the underlying prompt formatter.</summary>
    public RootInputPrompts Prompts => prompts;
    /// <summary>Gets whether the active input device is currently a gamepad.</summary>
    public bool IsGamepadActive => actions.Devices.ActiveDevice == InputDeviceKind.Gamepad;

    /// <summary>Gets the active first-person gameplay context.</summary>
    public InputContext GameplayContext => contexts[0];
    /// <summary>Gets the automap overlay context.</summary>
    public InputContext AutomapContext => contexts[1];
    /// <summary>Gets the automap free-pan context (active when follow mode is disabled).</summary>
    public InputContext AutomapPanContext => contexts[2];
    /// <summary>Gets the demo playback speed/abort context.</summary>
    public InputContext DemoPlaybackContext => contexts[3];
    /// <summary>Gets the title/intermission/finale screen-advance context.</summary>
    public InputContext ScreensContext => contexts[4];
    /// <summary>Gets the always-on menu-toggle and classic F-key shortcut context.</summary>
    public InputContext MenuShortcutsContext => contexts[5];
    /// <summary>Gets the open DOOM menu navigation context.</summary>
    public InputContext MenuContext => contexts[6];
    /// <summary>Gets the startup game-picker, missing-WAD, and net-lobby context.</summary>
    public InputContext LauncherContext => contexts[7];

    /// <summary>Gets the primary weapon fire action.</summary>
    public DigitalAction Fire => digitals[0];
    /// <summary>Gets the use/open doors and switches action.</summary>
    public DigitalAction Use => digitals[1];
    /// <summary>Gets the run/walk modifier hold action.</summary>
    public DigitalAction Run => digitals[2];
    /// <summary>Gets the classic strafe-on hold action.</summary>
    public DigitalAction StrafeOn => digitals[3];
    /// <summary>Gets the automap toggle action.</summary>
    public DigitalAction ToggleAutomap => digitals[4];
    /// <summary>Gets the quick-save action.</summary>
    public DigitalAction QuickSave => digitals[12];
    /// <summary>Gets the quick-load action.</summary>
    public DigitalAction QuickLoad => digitals[13];
    /// <summary>Gets the gameplay pause toggle action.</summary>
    public DigitalAction PauseGame => digitals[14];
    /// <summary>Gets the multiplayer chat open action.</summary>
    public DigitalAction Chat => digitals[15];
    /// <summary>Gets the coop spy camera cycle action.</summary>
    public DigitalAction SpyNext => digitals[16];
    /// <summary>Gets the demo recording stop action.</summary>
    public DigitalAction StopDemoRecord => digitals[17];

    /// <summary>Gets the automap follow-mode toggle action.</summary>
    public DigitalAction AutomapFollow => digitals[18];
    /// <summary>Gets the automap grid toggle action.</summary>
    public DigitalAction AutomapGrid => digitals[19];
    /// <summary>Gets the automap add-mark action.</summary>
    public DigitalAction AutomapAddMark => digitals[20];
    /// <summary>Gets the automap clear-marks action.</summary>
    public DigitalAction AutomapClearMarks => digitals[21];
    /// <summary>Gets the automap zoom-level toggle action.</summary>
    public DigitalAction AutomapToggleZoom => digitals[22];

    /// <summary>Gets the demo playback abort action.</summary>
    public DigitalAction DemoAbort => digitals[23];
    /// <summary>Gets the title/intermission/finale continue action.</summary>
    public DigitalAction ScreenContinue => digitals[24];

    /// <summary>Gets the open-menu toggle action.</summary>
    public DigitalAction ToggleMenu => digitals[25];
    /// <summary>Gets the F1 Read This shortcut action.</summary>
    public DigitalAction QuickHelp => digitals[26];
    /// <summary>Gets the F2 Save menu shortcut action.</summary>
    public DigitalAction QuickSaveMenu => digitals[27];
    /// <summary>Gets the F3 Load menu shortcut action.</summary>
    public DigitalAction QuickLoadMenu => digitals[28];
    /// <summary>Gets the F4 Sound menu shortcut action.</summary>
    public DigitalAction QuickSoundMenu => digitals[29];
    /// <summary>Gets the F5 Classic/Modern renderer toggle action.</summary>
    public DigitalAction ToggleRenderer => digitals[30];
    /// <summary>Gets the F7 Switch Game picker action.</summary>
    public DigitalAction SwitchGame => digitals[31];
    /// <summary>Gets the F8 HUD messages toggle action.</summary>
    public DigitalAction ToggleMessages => digitals[32];
    /// <summary>Gets the F10 Quit confirmation shortcut action.</summary>
    public DigitalAction QuickQuit => digitals[33];

    /// <summary>Gets the menu confirm/activate action.</summary>
    public DigitalAction MenuConfirm => digitals[34];
    /// <summary>Gets the menu back/close action.</summary>
    public DigitalAction MenuBack => digitals[35];
    /// <summary>Gets the menu fine-step slider hold action.</summary>
    public DigitalAction MenuFineAdjust => digitals[36];
    /// <summary>Gets the dialog explicit yes action.</summary>
    public DigitalAction MenuConfirmYes => digitals[37];
    /// <summary>Gets the dialog explicit no action.</summary>
    public DigitalAction MenuConfirmNo => digitals[38];
    /// <summary>Gets the controls-menu clear-binding action.</summary>
    public DigitalAction MenuClearBinding => digitals[39];

    /// <summary>Gets the launcher list confirm action.</summary>
    public DigitalAction LauncherConfirm => digitals[40];
    /// <summary>Gets the launcher back/quit action.</summary>
    public DigitalAction LauncherBack => digitals[41];
    /// <summary>Gets the missing-WAD rescan action.</summary>
    public DigitalAction LauncherRescan => digitals[42];

    /// <summary>Gets the forward/backward movement axis (-1 backward, +1 forward).</summary>
    public AxisAction MoveForward => axes[0];
    /// <summary>Gets the strafe axis (-1 left, +1 right).</summary>
    public AxisAction Strafe => axes[1];
    /// <summary>Gets the keyboard turn axis (-1 left, +1 right).</summary>
    public AxisAction Turn => axes[2];
    /// <summary>Gets the weapon cycling axis (-1 previous, +1 next).</summary>
    public AxisAction WeaponCycle => axes[3];
    /// <summary>Gets the viewport screen-size axis (-1 smaller, +1 larger).</summary>
    public AxisAction ScreenSize => axes[4];
    /// <summary>Gets the automap zoom axis (-1 zoom out, +1 zoom in).</summary>
    public AxisAction AutomapZoom => axes[5];
    /// <summary>Gets the demo playback speed axis (-1 slower, +1 faster).</summary>
    public AxisAction DemoSpeed => axes[6];
    /// <summary>Gets the launcher list vertical navigation axis (-1 up, +1 down).</summary>
    public AxisAction LauncherNavigate => axes[7];

    /// <summary>Gets the mouse and right-stick look delta vector.</summary>
    public Vector2Action Look => vectors[0];
    /// <summary>Gets the automap free-pan 2D vector.</summary>
    public Vector2Action AutomapPan => vectors[1];
    /// <summary>Gets the menu 2D navigation vector.</summary>
    public Vector2Action MenuNavigate => vectors[2];

    /// <summary>Returns the direct weapon-slot digital action for slot index 0..6 (keys 1..7).</summary>
    public DigitalAction WeaponSlot(int slotIndex) => digitals[5 + slotIndex];

    /// <summary>Formats the active binding label for <paramref name="id"/> in uppercase ASCII (zero allocations after first lookup).</summary>
    public string FormatUpperPrompt(InputActionId id, string fallback)
    {
        EnsureCacheCurrent();
        var key = (id, PromptFormatKind.Upper, fallback);

        if (formattedCache.TryGetValue(key, out var cached))
            return cached;

        var raw = prompts.FormatPrimary(id);
        var text = raw.Length > 0 ? raw.ToUpperInvariant() : fallback;
        formattedCache[key] = text;
        return text;
    }

    /// <summary>Formats a prefixed label with a bound key hint in parentheses, cached without per-frame allocations.</summary>
    public string FormatLabeledShortcut(string prefix, InputActionId id)
    {
        EnsureCacheCurrent();
        var key = (id, PromptFormatKind.Labeled, prefix);

        if (formattedCache.TryGetValue(key, out var cached))
            return cached;

        var raw = prompts.FormatPrimary(id);
        var text = raw.Length > 0 ? $"{prefix} ({raw.ToUpperInvariant()})" : prefix;
        formattedCache[key] = text;
        return text;
    }

    private void EnsureCacheCurrent()
    {
        var current = new PromptCacheKey(
            actions.Revision,
            actions.Devices.ActiveDevice,
            actions.Devices.ResolveGlyphStyle(actions.Settings.Gamepad.GlyphPreference));

        if (current != cacheKey)
        {
            cacheKey = current;
            formattedCache.Clear();
        }
    }

    private static InputContext[] DefineContexts(RootInputActions actions) =>
    [
        actions.DefineContext("Gameplay", InputPriority.Gameplay, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("Automap", InputPriority.ActiveTool, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("AutomapPan", InputPriority.ActiveTool + 10, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("DemoPlayback", InputPriority.ActiveTool, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("Screens", InputPriority.PauseMenu - 40, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("MenuShortcuts", InputPriority.PauseMenu - 20, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("Menu", InputPriority.PauseMenu, InputBlockPolicy.PassThrough, false),
        actions.DefineContext("Launcher", InputPriority.Ui, InputBlockPolicy.PassThrough, false),
    ];

    private static DigitalAction[] DefineDigitals(RootInputActions actions)
    {
        var hold = InputActionOptions.DefaultHold;
        const int any = InputPlayerRouting.AnyPlayer;

        return
        [
            actions.DefineDigital("Gameplay", "Fire", "Fire Weapon", "Gameplay", any, hold,
                InputBinding.Mouse(MouseButton.Left), InputBinding.Key(Keys.LeftControl),
                InputBinding.Key(Keys.RightControl), InputBinding.GamepadAxis(GamepadAxis.RightTrigger)),
            actions.DefineDigital("Gameplay", "Use", "Use / Open", "Gameplay", any, hold,
                InputBinding.Key(Keys.E), InputBinding.Key(Keys.Space),
                InputBinding.Gamepad(GamepadButtons.A), InputBinding.Gamepad(GamepadButtons.X)),
            actions.DefineDigital("Gameplay", "Run", "Run / Walk Toggle Hold", "Gameplay", any, hold,
                InputBinding.Key(Keys.LeftShift), InputBinding.Key(Keys.RightShift),
                InputBinding.GamepadAxis(GamepadAxis.LeftTrigger), InputBinding.Gamepad(GamepadButtons.LeftThumb)),
            actions.DefineDigital("Gameplay", "StrafeOn", "Strafe On", "Gameplay", any, hold,
                InputBinding.Key(Keys.LeftAlt), InputBinding.Key(Keys.RightAlt), InputBinding.Mouse(MouseButton.Right)),
            actions.DefineDigital("Gameplay", "ToggleAutomap", "Toggle Automap", "Gameplay", any, hold,
                InputBinding.Key(Keys.Tab), InputBinding.Gamepad(GamepadButtons.Back),
                InputBinding.Gamepad(GamepadButtons.DPadUp)),
            actions.DefineDigital("Gameplay", "Weapon1", "Weapon 1 (Fist / Chainsaw)", "Gameplay", any, hold, InputBinding.Key(Keys.D1)),
            actions.DefineDigital("Gameplay", "Weapon2", "Weapon 2 (Pistol)", "Gameplay", any, hold, InputBinding.Key(Keys.D2)),
            actions.DefineDigital("Gameplay", "Weapon3", "Weapon 3 (Shotgun)", "Gameplay", any, hold, InputBinding.Key(Keys.D3)),
            actions.DefineDigital("Gameplay", "Weapon4", "Weapon 4 (Chaingun)", "Gameplay", any, hold, InputBinding.Key(Keys.D4)),
            actions.DefineDigital("Gameplay", "Weapon5", "Weapon 5 (Rocket Launcher)", "Gameplay", any, hold, InputBinding.Key(Keys.D5)),
            actions.DefineDigital("Gameplay", "Weapon6", "Weapon 6 (Plasma Rifle)", "Gameplay", any, hold, InputBinding.Key(Keys.D6)),
            actions.DefineDigital("Gameplay", "Weapon7", "Weapon 7 (BFG 9000)", "Gameplay", any, hold, InputBinding.Key(Keys.D7)),
            actions.DefineDigital("Gameplay", "QuickSave", "Quick Save", "Gameplay", any, hold, InputBinding.Key(Keys.F6)),
            actions.DefineDigital("Gameplay", "QuickLoad", "Quick Load", "Gameplay", any, hold, InputBinding.Key(Keys.F9)),
            actions.DefineDigital("Gameplay", "PauseGame", "Pause Game", "Gameplay", any, hold, InputBinding.Key(Keys.Pause)),
            actions.DefineDigital("Gameplay", "Chat", "Open Multiplayer Chat", "Gameplay", any, hold, InputBinding.Key(Keys.T)),
            actions.DefineDigital("Gameplay", "SpyNext", "Cycle Coop Spy View", "Gameplay", any, hold, InputBinding.Key(Keys.Backslash)),
            actions.DefineDigital("Gameplay", "StopDemoRecord", "Stop Demo Recording", "Gameplay", any, hold, InputBinding.Key(Keys.Q)),

            actions.DefineDigital("Automap", "Follow", "Toggle Follow Mode", "Automap", any, hold,
                InputBinding.Key(Keys.F), InputBinding.Gamepad(GamepadButtons.Y)),
            actions.DefineDigital("Automap", "Grid", "Toggle Map Grid", "Automap", any, hold,
                InputBinding.Key(Keys.G), InputBinding.Gamepad(GamepadButtons.X)),
            actions.DefineDigital("Automap", "AddMark", "Place Map Mark", "Automap", any, hold,
                InputBinding.Key(Keys.M), InputBinding.Gamepad(GamepadButtons.A)),
            actions.DefineDigital("Automap", "ClearMarks", "Clear All Marks", "Automap", any, hold,
                InputBinding.Key(Keys.C), InputBinding.Gamepad(GamepadButtons.B)),
            actions.DefineDigital("Automap", "ToggleZoom", "Toggle Overview Zoom", "Automap", any, hold,
                InputBinding.Key(Keys.D0), InputBinding.Gamepad(GamepadButtons.RightThumb)),

            actions.DefineDigital("DemoPlayback", "Abort", "Stop Demo Playback",
                InputBinding.Key(Keys.Backspace), InputBinding.Gamepad(GamepadButtons.B)),

            actions.DefineDigital("Screens", "Continue", "Advance Screen",
                InputBinding.Key(Keys.Space), InputBinding.Key(Keys.Enter), InputBinding.Key(Keys.KeypadEnter),
                InputBinding.Mouse(MouseButton.Left), InputBinding.Gamepad(GamepadButtons.A)),

            actions.DefineDigital("MenuShortcuts", "ToggleMenu", "Open Menu",
                InputBinding.Key(Keys.Escape), InputBinding.Gamepad(GamepadButtons.Start)),
            actions.DefineDigital("MenuShortcuts", "QuickHelp", "Read This Help", InputBinding.Key(Keys.F1)),
            actions.DefineDigital("MenuShortcuts", "QuickSaveMenu", "Save Game Menu", InputBinding.Key(Keys.F2)),
            actions.DefineDigital("MenuShortcuts", "QuickLoadMenu", "Load Game Menu", InputBinding.Key(Keys.F3)),
            actions.DefineDigital("MenuShortcuts", "QuickSoundMenu", "Sound Volume Menu", InputBinding.Key(Keys.F4)),
            actions.DefineDigital("MenuShortcuts", "ToggleRenderer", "Toggle Classic / Modern Renderer", InputBinding.Key(Keys.F5)),
            actions.DefineDigital("MenuShortcuts", "SwitchGame", "Switch Game / WAD Picker", InputBinding.Key(Keys.F7)),
            actions.DefineDigital("MenuShortcuts", "ToggleMessages", "Toggle HUD Messages", InputBinding.Key(Keys.F8)),
            actions.DefineDigital("MenuShortcuts", "QuickQuit", "Quit Game Prompt", InputBinding.Key(Keys.F10)),

            actions.DefineDigital("Menu", "Confirm", "Confirm Menu Item",
                InputBinding.Key(Keys.Enter), InputBinding.Key(Keys.KeypadEnter),
                InputBinding.Key(Keys.Space), InputBinding.Gamepad(GamepadButtons.A)),
            actions.DefineDigital("Menu", "Back", "Menu Back / Close",
                InputBinding.Key(Keys.Escape), InputBinding.Gamepad(GamepadButtons.B), InputBinding.Gamepad(GamepadButtons.Start)),
            actions.DefineDigital("Menu", "FineAdjust", "Fine Slider Step", "Menu", any, hold,
                InputBinding.Modifier(InputModifierMask.Shift), InputBinding.Gamepad(GamepadButtons.LeftBumper)),
            actions.DefineDigital("Menu", "ConfirmYes", "Dialog Yes", InputBinding.Key(Keys.Y)),
            actions.DefineDigital("Menu", "ConfirmNo", "Dialog No", InputBinding.Key(Keys.N)),
            actions.DefineDigital("Menu", "ClearBinding", "Clear Selected Control",
                InputBinding.Key(Keys.Delete), InputBinding.Key(Keys.Backspace), InputBinding.Gamepad(GamepadButtons.X)),

            actions.DefineDigital("Launcher", "Confirm", "Launch Selected Game",
                InputBinding.Key(Keys.Enter), InputBinding.Key(Keys.KeypadEnter), InputBinding.Gamepad(GamepadButtons.A)),
            actions.DefineDigital("Launcher", "Back", "Back / Quit",
                InputBinding.Key(Keys.Escape), InputBinding.Gamepad(GamepadButtons.B)),
            actions.DefineDigital("Launcher", "Rescan", "Rescan WAD Folders",
                InputBinding.Key(Keys.R), InputBinding.Gamepad(GamepadButtons.Y)),
        ];
    }

    private static AxisAction[] DefineAxes(RootInputActions actions)
    {
        var invertStick = new InputBindingProcessors(1f, true, null, null, null, null);
        return
        [
            actions.DefineAxis("Gameplay", "MoveForward", "Move Forward / Backward",
                InputBinding.Axis(Keys.S, Keys.W),
                InputBinding.Axis(Keys.Down, Keys.Up),
                InputBinding.GamepadAxis(GamepadAxis.LeftY).WithProcessors(invertStick))
                .WithLabels("backward", "forward"),
            actions.DefineAxis("Gameplay", "Strafe", "Strafe Left / Right",
                InputBinding.Axis(Keys.A, Keys.D),
                InputBinding.GamepadAxis(GamepadAxis.LeftX))
                .WithLabels("left", "right"),
            actions.DefineAxis("Gameplay", "Turn", "Turn Left / Right",
                InputBinding.Axis(Keys.Left, Keys.Right))
                .WithLabels("left", "right"),
            actions.DefineAxis("Gameplay", "WeaponCycle", "Cycle Weapons",
                InputBinding.WheelY(),
                InputBinding.Axis(GamepadButtons.LeftBumper, GamepadButtons.RightBumper),
                InputBinding.Axis(GamepadButtons.DPadLeft, GamepadButtons.DPadRight))
                .WithLabels("previous", "next"),
            actions.DefineAxis("Gameplay", "ScreenSize", "Viewport Screen Size",
                InputBinding.Axis(Keys.Minus, Keys.Equal),
                InputBinding.Axis(Keys.KeypadSubtract, Keys.KeypadAdd))
                .WithLabels("smaller", "larger"),
            actions.DefineAxis("Automap", "Zoom", "Automap Zoom",
                InputBinding.Axis(Keys.Minus, Keys.Equal),
                InputBinding.Axis(Keys.KeypadSubtract, Keys.KeypadAdd),
                InputBinding.Axis(GamepadButtons.LeftBumper, GamepadButtons.RightBumper))
                .WithLabels("zoom out", "zoom in"),
            actions.DefineAxis("DemoPlayback", "Speed", "Demo Playback Speed",
                InputBinding.Axis(Keys.LeftBracket, Keys.RightBracket),
                InputBinding.Axis(GamepadButtons.LeftBumper, GamepadButtons.RightBumper))
                .WithLabels("slower", "faster"),
            actions.DefineAxis("Launcher", "Navigate", "Navigate List",
                InputBinding.Axis(Keys.Up, Keys.Down),
                InputBinding.Axis(GamepadButtons.DPadUp, GamepadButtons.DPadDown),
                InputBinding.GamepadAxis(GamepadAxis.LeftY))
                .WithLabels("up", "down"),
        ];
    }

    private static Vector2Action[] DefineVectors(RootInputActions actions)
    {
        var stickLook = new InputBindingProcessors(2.75f, false, null, null, null, null);
        return
        [
            actions.DefineVector2("Gameplay", "Look", "Look / Turn", "Gameplay", InputPlayerRouting.AnyPlayer,
                InputActionOptions.DefaultLook,
                InputBinding.MouseDelta(),
                InputBinding.Stick(GamepadStick.Right).WithProcessors(stickLook)),
            actions.DefineVector2("AutomapPan", "Pan", "Pan Automap",
                InputBinding.Arrows(), InputBinding.DPad(), InputBinding.Stick(GamepadStick.Left)),
            actions.DefineVector2("Menu", "Navigate", "Menu Navigation",
                InputBinding.Arrows(), InputBinding.Wasd(), InputBinding.DPad(), InputBinding.Stick(GamepadStick.Left)),
        ];
    }

    private enum PromptFormatKind : byte { Upper, Labeled }
    private readonly record struct PromptCacheKey(long Revision, InputDeviceKind Device, GamepadGlyphStyle GlyphStyle);
}

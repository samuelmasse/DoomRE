namespace DoomRE;

/// <summary>Bridges DOOM's in-game Controls menu to <see cref="AppControls"/> and <see cref="InputRebindCapture"/>.</summary>
[App]
public class AppControlsMenuAdapter(AppControls controls)
{
    /// <summary>Number of rebindable action rows shown above Reset Defaults.</summary>
    public const int RowCount = 11;

    private readonly InputRebindCapture capture = new(controls.Actions, controls.Prompts);
    private readonly ControlRow[] rows = BuildRows(controls);
    private readonly string[] formattedValues = new string[RowCount];
    private string footerHint = "";
    private CacheKey cacheKey;

    /// <summary>Gets the underlying <see cref="AppControls"/> registry.</summary>
    public AppControls Controls => controls;

    /// <summary>Gets whether interactive press-to-bind capture is currently listening.</summary>
    public bool IsCapturing => capture.IsCapturing;

    /// <summary>Gets the uppercase label for row <paramref name="rowIndex"/>.</summary>
    public string GetLabel(int rowIndex) => rows[rowIndex].Label;

    /// <summary>Gets the cached uppercase active-device binding label for row <paramref name="rowIndex"/>.</summary>
    public string FormatValue(int rowIndex)
    {
        RefreshCache();
        return formattedValues[rowIndex];
    }

    /// <summary>Gets the cached uppercase footer hint for the Controls menu.</summary>
    public string FormatFooterHint()
    {
        RefreshCache();
        return footerHint;
    }

    /// <summary>Starts capturing a keyboard, mouse, or gamepad binding for row <paramref name="rowIndex"/>.</summary>
    public void BeginCapture(int rowIndex)
    {
        var row = rows[rowIndex];
        var filter = InputCaptureFilter.Keyboard | InputCaptureFilter.Mouse | InputCaptureFilter.Gamepad;
        capture.Begin(row.ActionId, -1, filter);
    }

    /// <summary>Cancels any active capture session.</summary>
    public void CancelCapture() => capture.Cancel();

    /// <summary>Polls active capture; returns true once capture completes or is cancelled.</summary>
    public bool PollCapture(int rowIndex, out bool bound)
    {
        bound = false;

        if (!capture.IsCapturing)
            return true;

        var captured = capture.Poll(out var cancelled);

        if (cancelled)
            return true;

        if (captured == null)
            return false;

        ApplyCapturedBinding(rows[rowIndex], captured);
        bound = true;
        return true;
    }

    /// <summary>Clears the active device's binding on row <paramref name="rowIndex"/>.</summary>
    public bool ClearRow(int rowIndex)
    {
        if ((uint)rowIndex >= RowCount)
            return false;

        var row = rows[rowIndex];

        if (!controls.Actions.TryGetDefinition(row.ActionId, out var def) || def.Bindings.IsEmpty)
            return false;

        var wantGamepad = controls.IsGamepadActive;
        var updated = new List<InputBinding>(def.Bindings.Length);
        var removed = false;

        for (var i = 0; i < def.Bindings.Length; i++)
        {
            var binding = def.Bindings[i];

            if (!removed && binding.IsGamepad == wantGamepad)
            {
                removed = true;
                continue;
            }

            updated.Add(binding);
        }

        if (!removed)
            return false;

        controls.Actions.SetBindings(row.ActionId, CollectionsMarshal.AsSpan(updated));
        return true;
    }

    /// <summary>Resets all control bindings and tuning settings to defaults.</summary>
    public void ResetDefaults() => controls.Actions.ResetAll();

    private void ApplyCapturedBinding(ControlRow row, InputBinding captured)
    {
        if (!controls.Actions.TryGetDefinition(row.ActionId, out var def))
            return;

        if (row.AxisHalf < 0)
        {
            ApplyDigitalBinding(row.ActionId, def, captured);
            return;
        }

        ApplyAxisHalfBinding(row.ActionId, def, row.AxisHalf, captured);
    }

    private void ApplyDigitalBinding(InputActionId actionId, InputActionDefinition def, InputBinding captured)
    {
        var list = new List<InputBinding>(def.Bindings.Length + 1);

        for (var i = 0; i < def.Bindings.Length; i++)
            list.Add(def.Bindings[i]);

        var matchIdx = -1;

        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].IsGamepad == captured.IsGamepad)
            {
                matchIdx = i;
                break;
            }
        }

        if (matchIdx >= 0)
            list[matchIdx] = captured;
        else if (captured.IsGamepad)
            list.Add(captured);
        else list.Insert(0, captured);

        controls.Actions.SetBindings(actionId, CollectionsMarshal.AsSpan(list));
    }

    private void ApplyAxisHalfBinding(InputActionId actionId, InputActionDefinition def, int halfIndex, InputBinding captured)
    {
        var step = captured.Primary;

        if (step.IsEmpty)
            return;

        var list = new List<InputBinding>(def.Bindings.Length + 1);

        for (var i = 0; i < def.Bindings.Length; i++)
            list.Add(def.Bindings[i]);

        var compositeIdx = -1;

        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Kind == InputBindingKind.AxisComposite && list[i].IsGamepad == captured.IsGamepad)
            {
                compositeIdx = i;
                break;
            }
        }

        if (compositeIdx >= 0)
        {
            var existing = list[compositeIdx];
            var neg = halfIndex == 0 ? step : existing.Steps[0];
            var pos = halfIndex == 1 ? step : existing.Steps[1];
            list[compositeIdx] = InputBinding.Axis(neg, pos).WithProcessors(existing.Processors);
        }
        else
        {
            var counterpart = ResolveCounterpartStep(step, list, halfIndex);
            var neg = halfIndex == 0 ? step : counterpart;
            var pos = halfIndex == 1 ? step : counterpart;
            var created = InputBinding.Axis(neg, pos);

            if (captured.IsGamepad)
                list.Add(created);
            else list.Insert(0, created);
        }

        controls.Actions.SetBindings(actionId, CollectionsMarshal.AsSpan(list));
    }

    private static InputStep ResolveCounterpartStep(InputStep step, List<InputBinding> existing, int halfIndex)
    {
        if (step.Source == InputSourceKind.GamepadButton)
        {
            var opposite = (GamepadButtons)step.Code switch
            {
                GamepadButtons.DPadUp => GamepadButtons.DPadDown,
                GamepadButtons.DPadDown => GamepadButtons.DPadUp,
                GamepadButtons.DPadLeft => GamepadButtons.DPadRight,
                GamepadButtons.DPadRight => GamepadButtons.DPadLeft,
                GamepadButtons.LeftBumper => GamepadButtons.RightBumper,
                GamepadButtons.RightBumper => GamepadButtons.LeftBumper,
                _ => GamepadButtons.None,
            };

            if (opposite != GamepadButtons.None)
                return InputStep.Gamepad(opposite);
        }

        if (step.Source == InputSourceKind.GamepadAxisPositive)
            return step with { Source = InputSourceKind.GamepadAxisNegative };

        if (step.Source == InputSourceKind.GamepadAxisNegative)
            return step with { Source = InputSourceKind.GamepadAxisPositive };

        var otherHalf = halfIndex == 0 ? 1 : 0;

        for (var i = 0; i < existing.Count; i++)
        {
            if (existing[i].Kind == InputBindingKind.AxisComposite && !existing[i].Steps[otherHalf].IsEmpty)
                return existing[i].Steps[otherHalf];
        }

        return step;
    }

    private void RefreshCache()
    {
        var actions = controls.Actions;
        var style = actions.Devices.ResolveGlyphStyle(actions.Settings.Gamepad.GlyphPreference);
        var current = new CacheKey(actions.Revision, actions.Devices.ActiveDevice, style);

        if (current == cacheKey)
            return;

        cacheKey = current;
        var wantGamepad = current.Device == InputDeviceKind.Gamepad;

        for (var i = 0; i < RowCount; i++)
            formattedValues[i] = FormatRow(rows[i], wantGamepad, style);

        var confirm = controls.FormatUpperPrompt(controls.MenuConfirm.Id, "ENTER");
        var clear = controls.FormatUpperPrompt(controls.MenuClearBinding.Id, "DEL");
        var back = controls.FormatUpperPrompt(controls.MenuBack.Id, "ESC");
        footerHint = $"{confirm}: REBIND  {clear}: CLEAR  {back}: BACK";
    }

    private string FormatRow(ControlRow row, bool wantGamepad, GamepadGlyphStyle style)
    {
        if (row.AxisHalf < 0)
            return controls.FormatUpperPrompt(row.ActionId, "UNBOUND");

        if (!controls.Actions.TryGetDefinition(row.ActionId, out var def))
            return "UNBOUND";

        for (var i = 0; i < def.Bindings.Length; i++)
        {
            var binding = def.Bindings[i];

            if (binding.Kind != InputBindingKind.AxisComposite || binding.IsGamepad != wantGamepad)
                continue;

            var step = binding.Steps[row.AxisHalf];
            return step.IsEmpty ? "UNBOUND" : controls.Prompts.FormatStep(step, style).ToUpperInvariant();
        }

        if (wantGamepad && !string.IsNullOrEmpty(row.GamepadFallback))
            return row.GamepadFallback;

        for (var i = 0; i < def.Bindings.Length; i++)
        {
            var binding = def.Bindings[i];

            if (binding.Kind == InputBindingKind.AxisComposite)
            {
                var step = binding.Steps[row.AxisHalf];
                return step.IsEmpty ? "UNBOUND" : controls.Prompts.FormatStep(step, style).ToUpperInvariant();
            }
        }

        return "UNBOUND";
    }

    private static ControlRow[] BuildRows(AppControls controls) =>
    [
        new("MOVE FORWARD", controls.MoveForward.Id, 1, "LS UP"),
        new("MOVE BACKWARD", controls.MoveForward.Id, 0, "LS DOWN"),
        new("STRAFE LEFT", controls.Strafe.Id, 0, "LS LEFT"),
        new("STRAFE RIGHT", controls.Strafe.Id, 1, "LS RIGHT"),
        new("TURN LEFT", controls.Turn.Id, 0, "RS LEFT"),
        new("TURN RIGHT", controls.Turn.Id, 1, "RS RIGHT"),
        new("FIRE", controls.Fire.Id, -1, ""),
        new("USE / OPEN", controls.Use.Id, -1, ""),
        new("RUN", controls.Run.Id, -1, ""),
        new("STRAFE ON", controls.StrafeOn.Id, -1, ""),
        new("AUTOMAP", controls.ToggleAutomap.Id, -1, ""),
    ];

    private readonly record struct ControlRow(string Label, InputActionId ActionId, int AxisHalf, string GamepadFallback);
    private readonly record struct CacheKey(long Revision, InputDeviceKind Device, GamepadGlyphStyle GlyphStyle);
}

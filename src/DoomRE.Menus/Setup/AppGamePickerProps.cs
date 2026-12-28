namespace DoomRE;

/// <summary>Data and callbacks passed to <see cref="AppGamePickerMenu"/>.</summary>
public record AppGamePickerProps(
    IReadOnlyList<AppGamePickerGroup> Groups,
    IReadOnlyList<AppGamePickerRow> Games,
    IReadOnlyList<AppGamePickerMod> Mods,
    string ModsLocation,
    string GameDataDirectory,
    int FilterThreshold,
    Func<string> GetFilter,
    Action<string> SetFilter,
    Func<AppGamePickerRow, bool> IsVisible,
    Func<int, bool> HasVisibleInGroup,
    Func<int> GetKeyboardIndex,
    Action ClearKeyboardSelection,
    Action<AppDiscoveredWad> LaunchGame,
    Func<AppDiscoveredWad, bool> IsPwadEnabled,
    Action<AppDiscoveredWad> TogglePwad,
    Action OpenGameDataFolder,
    Action OpenSettings,
    Action Cancel,
    string CancelLabel);

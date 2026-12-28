namespace DoomRE;

/// <summary>Explicit display state and action callbacks passed into <see cref="AppMissingWadMenu"/>.</summary>
public record AppMissingWadProps(
    string GameDataDirectory,
    string? RequestedIwad,
    Func<string> GetStatus,
    Action OpenGameDataFolder,
    Action OpenSteam,
    Action OpenFreedoom,
    Action Rescan,
    Action Quit);

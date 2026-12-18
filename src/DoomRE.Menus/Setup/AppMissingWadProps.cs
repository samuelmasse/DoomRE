namespace DoomRE;

/// <summary>Explicit display state and action callbacks passed into <see cref="AppMissingWadMenu"/>.</summary>
public record AppMissingWadProps(
    string WadsDirectory,
    string? RequestedIwad,
    Func<string> GetStatus,
    Action OpenWadsFolder,
    Action OpenSteam,
    Action OpenFreedoom,
    Action Rescan,
    Action Quit);

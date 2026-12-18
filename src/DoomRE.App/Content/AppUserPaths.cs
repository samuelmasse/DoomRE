namespace DoomRE;

/// <summary>Resolves and initializes user-owned DoomRE directories under <c>Documents/My Games/DoomRE</c>.</summary>
[App]
public class AppUserPaths
{
    private readonly GameUserPaths paths = new("DoomRE");

    /// <summary>Gets the root user data directory (<c>Documents/My Games/DoomRE</c>).</summary>
    public string RootDirectory => paths.RootDirectory;

    /// <summary>Gets the drop-in WAD directory (<c>Documents/My Games/DoomRE/Wads</c>).</summary>
    public string WadsDirectory => paths.Resolve("Wads");

    /// <summary>Gets the savegame directory (<c>Documents/My Games/DoomRE/Saves</c>).</summary>
    public string SavesDirectory => paths.SavesDirectory;

    /// <summary>Gets the persisted settings file path (<c>Documents/My Games/DoomRE/Settings.toml</c>).</summary>
    public string SettingsPath => paths.SettingsPath;

    /// <summary>Gets the persisted window configuration file path (<c>Documents/My Games/DoomRE/Window.toml</c>).</summary>
    public string WindowConfigPath => paths.WindowConfigPath;

    /// <summary>Gets the persisted controls configuration file path (<c>Documents/My Games/DoomRE/Controls.toml</c>).</summary>
    public string ControlsConfigPath => paths.ControlsConfigPath;

    /// <summary>Creates the DoomRE root, <c>Wads/</c>, and <c>Saves/</c> directories if they do not exist.</summary>
    public void EnsureDirectories()
    {
        paths.EnsureCreated();
        Directory.CreateDirectory(WadsDirectory);
        Directory.CreateDirectory(SavesDirectory);
    }
}

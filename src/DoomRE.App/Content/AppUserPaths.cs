namespace DoomRE;

/// <summary>Resolves and initializes user-owned DoomRE directories under <c>Documents/My Games/DoomRE</c>.</summary>
[App]
public class AppUserPaths
{
    private readonly string rootDirectory;

    /// <summary>Gets the root user data directory (<c>Documents/My Games/DoomRE</c>).</summary>
    public string RootDirectory => rootDirectory;
    /// <summary>Gets the drop-in WAD directory (<c>Documents/My Games/DoomRE/wads</c>).</summary>
    public string WadsDirectory => Path.Combine(rootDirectory, "wads");
    /// <summary>Gets the savegame directory (<c>Documents/My Games/DoomRE/saves</c>).</summary>
    public string SavesDirectory => Path.Combine(rootDirectory, "saves");
    /// <summary>Gets the persisted configuration file path (<c>Documents/My Games/DoomRE/doomre.cfg</c>).</summary>
    public string ConfigPath => Path.Combine(rootDirectory, "doomre.cfg");
    /// <summary>Gets the persisted window configuration file path (<c>Documents/My Games/DoomRE/window.toml</c>).</summary>
    public string WindowConfigPath => Path.Combine(rootDirectory, "window.toml");

    /// <summary>Resolves the active user directory root for the current user account.</summary>
    public AppUserPaths()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        if (string.IsNullOrWhiteSpace(docs))
            docs = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        rootDirectory = Path.Combine(docs, "My Games", "DoomRE");
    }

    /// <summary>Creates the DoomRE root, <c>wads/</c>, and <c>saves/</c> directories if they do not exist.</summary>
    public void EnsureDirectories()
    {
        Directory.CreateDirectory(rootDirectory);
        Directory.CreateDirectory(WadsDirectory);
        Directory.CreateDirectory(SavesDirectory);
    }
}

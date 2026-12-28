namespace DoomRE;

/// <summary>Initializes user directories and loads the resolved DOOM IWAD stack when present.</summary>
[AppLoader]
public class AppLoader(
    Log log,
    GameUserPaths userPaths,
    AppLaunchOptions options,
    AppInstallation installation,
    AppWadContent wadContent)
{
    /// <summary>Creates <c>Documents/My Games/DoomRE/</c> and loads the active IWAD.</summary>
    public void Run() => Run(true);

    /// <summary>Creates <c>Documents/My Games/DoomRE/</c> and loads the active IWAD when <paramref name="loadIwad"/> is true.</summary>
    public void Run(bool loadIwad)
    {
        userPaths.EnsureCreated();
        Directory.CreateDirectory(userPaths.GameDataDirectory);
        Directory.CreateDirectory(userPaths.SavesDirectory);

        if (!loadIwad)
            return;

        if (!installation.TryResolveIwad(options, out var iwadPath, out var error))
        {
            wadContent.SetMissing(error);
            log.Warn(error);
            return;
        }

        wadContent.Load(iwadPath, options.PwadPaths);
        log.Info($"Loaded {wadContent.Identity.DisplayName} from '{iwadPath}' ({wadContent.Archive.LumpCount} lumps, " +
            $"{wadContent.Textures.TextureCount} textures, {wadContent.Textures.FlatCount} flats, " +
            $"{wadContent.Sprites.SpriteCount} sprites).");
    }
}

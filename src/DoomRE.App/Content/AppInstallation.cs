namespace DoomRE;

/// <summary>Discovers DOOM IWADs across configured game data, <c>Documents/My Games/DoomRE/GameData</c>, and Steam libraries.</summary>
[App]
public class AppInstallation(GameUserPaths userPaths, RootGameDataConfig gameData)
{
    /// <summary>Steam AppID for DOOM + DOOM II (formerly The Ultimate DOOM).</summary>
    public const int UltimateDoomSteamAppId = 2280;

    /// <summary>Steam <c>steamapps/common</c> folder name for DOOM + DOOM II.</summary>
    public const string UltimateDoomSteamFolderName = "Ultimate Doom";

    /// <summary>Steam AppID for classic DOOM II.</summary>
    public const int Doom2SteamAppId = 2300;

    /// <summary>Steam <c>steamapps/common</c> folder name for classic DOOM II.</summary>
    public const string Doom2SteamFolderName = "Doom 2";

    /// <summary>Steam AppID for Final DOOM.</summary>
    public const int FinalDoomSteamAppId = 2290;

    /// <summary>Steam <c>steamapps/common</c> folder name for Final DOOM.</summary>
    public const string FinalDoomSteamFolderName = "Final Doom";

    private static readonly string[] KnownIwadNames =
    [
        "DOOM.WAD",
        "DOOMU.WAD",
        "DOOM2.WAD",
        "PLUTONIA.WAD",
        "TNT.WAD",
        "DOOM1.WAD",
        "FREEDOOM1.WAD",
        "FREEDOOM2.WAD",
    ];

    /// <summary>Creates an installation resolver from environment (<c>DOOMRE_GAME_DATA</c>), <c>My Games/DoomRE/GameData</c>, and Steam.</summary>
    public static AppInstallation CreateDefault()
    {
        var loaded = new ConfigBuilder()
            .WithEnvPrefix("DOOMRE")
            .Add<RootGameDataConfig>()
            .Build([]);
        var config = loaded.ErrorMessage == null ? loaded.Get<RootGameDataConfig>() : new RootGameDataConfig();
        return new(new GameUserPaths("DoomRE"), config);
    }

    /// <summary>Discovers all installed IWADs in priority order across configured game data, My Games, and Steam.</summary>
    public List<AppDiscoveredWad> DiscoverIwads()
    {
        var results = new List<AppDiscoveredWad>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (dir, group) in EnumerateSearchDirectories())
        {
            var wadFiles = IndexWadFiles(dir);

            foreach (var name in KnownIwadNames)
            {
                if (wadFiles.TryGetValue(name, out var path) && seenPaths.Add(path))
                    results.Add(new(name, path, group));
            }

            if (group is "GameData" or "UserData")
                AddCustomIwads(wadFiles, group, seenPaths, results);
        }

        return results;
    }

    /// <summary>Discovers deduplicated classic DOOM IWADs across configured game data, My Games, and Steam Classic.</summary>
    public List<AppDiscoveredWad> DiscoverClassicIwads()
    {
        var results = new List<AppDiscoveredWad>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var wad in DiscoverIwads())
        {
            if (wad.SourceGroup.EndsWith("Rerelease", StringComparison.OrdinalIgnoreCase))
                continue;

            if (seenNames.Add(wad.FileName))
                results.Add(wad);
        }

        return results;
    }

    /// <summary>Discovers deduplicated IWADs for the startup picker (GameData &gt; My Games &gt; Steam Classic &gt; Steam Rerelease).</summary>
    public List<AppDiscoveredWad> DiscoverLaunchableIwads()
    {
        var results = new List<AppDiscoveredWad>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var wad in DiscoverIwads())
        {
            if (seenNames.Add(wad.FileName))
                results.Add(wad);
        }

        return results;
    }

    /// <summary>Discovers PWAD mod files (<c>PWAD</c> header) in configured game data or <c>Documents/My Games/DoomRE/GameData</c>.</summary>
    public List<AppDiscoveredWad> DiscoverPwads()
    {
        var results = new List<AppDiscoveredWad>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(gameData.GameData))
            CollectPwads(Path.GetFullPath(gameData.GameData), "GameData", seen, results);

        CollectPwads(userPaths.GameDataDirectory, "UserData", seen, results);
        return results;
    }

    /// <summary>Maps an IWAD filename to a human-readable DOOM game title.</summary>
    public static string GetDisplayTitle(string fileName) => fileName.ToUpperInvariant() switch
    {
        "DOOM.WAD" or "DOOMU.WAD" => "The Ultimate DOOM",
        "DOOM2.WAD" => "DOOM II: Hell on Earth",
        "PLUTONIA.WAD" => "Final DOOM: The Plutonia Experiment",
        "TNT.WAD" => "Final DOOM: TNT Evilution",
        "DOOM1.WAD" => "DOOM Shareware",
        "FREEDOOM1.WAD" => "Freedoom: Phase 1",
        "FREEDOOM2.WAD" => "Freedoom: Phase 2",
        _ => Path.GetFileNameWithoutExtension(fileName),
    };

    /// <summary>Returns whether startup should open the interactive game picker instead of booting a single IWAD.</summary>
    public bool ShouldShowGamePicker(AppLaunchOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.IwadPath)
            || !string.IsNullOrWhiteSpace(options.PlayDemo)
            || !string.IsNullOrWhiteSpace(options.JoinAddress)
            || options.WarpMap.HasValue
            || options.HostPlayerCount >= 2)
            return false;

        var iwadCount = DiscoverLaunchableIwads().Count;
        return iwadCount > 1 || (iwadCount == 1 && DiscoverPwads().Count > 0);
    }

    /// <summary>Resolves the active IWAD path from <paramref name="options"/>, configured game data, My Games, or Steam.</summary>
    public bool TryResolveIwad(AppLaunchOptions options, out string iwadPath, out string error)
    {
        if (!string.IsNullOrWhiteSpace(options.IwadPath))
            return TryResolveExplicitIwad(options.IwadPath, out iwadPath, out error);

        var discovered = DiscoverIwads();

        if (discovered.Count > 0)
        {
            iwadPath = discovered[0].FullPath;
            error = string.Empty;
            return true;
        }

        iwadPath = string.Empty;
        error = $"No DOOM IWAD found. Install DOOM + DOOM II on Steam, copy .wad files into "
            + $"'{userPaths.GameDataDirectory}', pass --game-data / --iwad, or set 'DOOMRE_GAME_DATA'.";
        return false;
    }

    /// <summary>Returns ordered WAD search directories and source group tags across configured game data, My Games, and Steam.</summary>
    public List<(string Dir, string Group)> GetSearchDirectories() => EnumerateSearchDirectories();

    private bool TryResolveExplicitIwad(string requested, out string iwadPath, out string error)
    {
        if (File.Exists(requested))
        {
            iwadPath = Path.GetFullPath(requested);
            error = string.Empty;
            return true;
        }

        var fileName = Path.GetFileName(requested);
        var withExt = fileName.EndsWith(".wad", StringComparison.OrdinalIgnoreCase) ? fileName : $"{fileName}.wad";

        foreach (var (dir, _) in EnumerateSearchDirectories())
        {
            var wadFiles = IndexWadFiles(dir);

            if (wadFiles.TryGetValue(fileName, out var exact) || wadFiles.TryGetValue(withExt, out exact))
            {
                iwadPath = exact;
                error = string.Empty;
                return true;
            }
        }

        iwadPath = string.Empty;
        error = $"Requested IWAD '{requested}' was not found.";
        return false;
    }

    private List<(string Dir, string Group)> EnumerateSearchDirectories()
    {
        var dirs = new List<(string, string)>();
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        AddConfiguredDirectories(dirs, seen);
        AddIfExists(userPaths.GameDataDirectory, "UserData", dirs, seen);
        AddSteamDirectories(dirs, seen);
        return dirs;
    }

    private void AddConfiguredDirectories(List<(string, string)> dirs, HashSet<string> seen)
    {
        if (string.IsNullOrWhiteSpace(gameData.GameData))
            return;

        var root = Path.GetFullPath(gameData.GameData);

        if (!Directory.Exists(root))
            return;

        AddIfExists(root, "GameData", dirs, seen);
        AddIfExists(Path.Combine(root, "base"), "GameData", dirs, seen);
        AddIfExists(Path.Combine(root, "base", "doom2"), "GameData", dirs, seen);
        AddIfExists(Path.Combine(root, "base", "plutonia"), "GameData", dirs, seen);
        AddIfExists(Path.Combine(root, "base", "tnt"), "GameData", dirs, seen);
        AddIfExists(Path.Combine(root, "rerelease"), "GameData Rerelease", dirs, seen);
    }

    private static void AddSteamDirectories(List<(string, string)> dirs, HashSet<string> seen)
    {
        var ultimate = SteamLibraryLocator.FindGameDirectory(UltimateDoomSteamAppId, UltimateDoomSteamFolderName);

        if (ultimate != null)
        {
            AddIfExists(Path.Combine(ultimate, "base"), "Steam Classic", dirs, seen);
            AddIfExists(Path.Combine(ultimate, "base", "doom2"), "Steam Classic", dirs, seen);
            AddIfExists(Path.Combine(ultimate, "base", "plutonia"), "Steam Classic", dirs, seen);
            AddIfExists(Path.Combine(ultimate, "base", "tnt"), "Steam Classic", dirs, seen);
        }

        var doom2 = SteamLibraryLocator.FindGameDirectory(Doom2SteamAppId, Doom2SteamFolderName);

        if (doom2 != null)
            AddIfExists(Path.Combine(doom2, "base"), "Steam Classic", dirs, seen);

        var finalDoom = SteamLibraryLocator.FindGameDirectory(FinalDoomSteamAppId, FinalDoomSteamFolderName);

        if (finalDoom != null)
            AddIfExists(Path.Combine(finalDoom, "base"), "Steam Classic", dirs, seen);

        if (ultimate != null)
            AddIfExists(Path.Combine(ultimate, "rerelease"), "Steam Rerelease", dirs, seen);
    }

    private static void CollectPwads(string dir, string group, HashSet<string> seen, List<AppDiscoveredWad> results)
    {
        if (!Directory.Exists(dir))
            return;

        foreach (var file in Directory.EnumerateFiles(dir).OrderBy(static f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!file.EndsWith(".wad", StringComparison.OrdinalIgnoreCase))
                continue;

            var fullPath = Path.GetFullPath(file);

            if (HasWadMagic(fullPath, "PWAD"u8) && seen.Add(fullPath))
                results.Add(new(Path.GetFileName(file), fullPath, group));
        }
    }

    private static Dictionary<string, string> IndexWadFiles(string dir)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(dir))
        {
            if (!file.EndsWith(".wad", StringComparison.OrdinalIgnoreCase))
                continue;

            var name = Path.GetFileName(file);
            map.TryAdd(name, Path.GetFullPath(file));
        }

        return map;
    }

    private static void AddCustomIwads(
        Dictionary<string, string> wadFiles,
        string group,
        HashSet<string> seenPaths,
        List<AppDiscoveredWad> results)
    {
        foreach (var (name, fullPath) in wadFiles.OrderBy(static kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (seenPaths.Contains(fullPath) || !IsIwadHeader(fullPath))
                continue;

            seenPaths.Add(fullPath);
            results.Add(new(name.ToUpperInvariant(), fullPath, group));
        }
    }

    private static bool IsIwadHeader(string fullPath) => HasWadMagic(fullPath, "IWAD"u8);

    private static bool HasWadMagic(string fullPath, ReadOnlySpan<byte> expected)
    {
        var info = new FileInfo(fullPath);

        if (!info.Exists || info.Length < 12)
            return false;

        using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Span<byte> magic = stackalloc byte[4];
        return fs.Read(magic) == 4 && magic.SequenceEqual(expected);
    }

    private static void AddIfExists(string path, string group, List<(string, string)> dirs, HashSet<string> seen)
    {
        if (!Directory.Exists(path))
            return;

        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        if (seen.Add(normalized))
            dirs.Add((normalized, group));
    }
}

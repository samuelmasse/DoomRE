namespace DoomRE;

/// <summary>Discovers DOOM IWADs across CLI arguments, <c>Documents/My Games/DoomRE</c>, and Steam libraries.</summary>
[App]
public class AppInstallation(AppUserPaths userPaths)
{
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

    /// <summary>Discovers all installed IWADs in priority order across My Games and Steam.</summary>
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

            if (group == "My Games")
                AddCustomIwads(wadFiles, group, seenPaths, results);
        }

        return results;
    }

    /// <summary>Discovers deduplicated classic DOOM IWADs across My Games and Steam Classic.</summary>
    public List<AppDiscoveredWad> DiscoverClassicIwads()
    {
        var results = new List<AppDiscoveredWad>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var wad in DiscoverIwads())
        {
            if (string.Equals(wad.SourceGroup, "Steam Rerelease", StringComparison.OrdinalIgnoreCase))
                continue;

            if (seenNames.Add(wad.FileName))
                results.Add(wad);
        }

        return results;
    }

    /// <summary>Discovers deduplicated IWADs for the startup picker (My Games &gt; Steam Classic &gt; Steam Rerelease).</summary>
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

    /// <summary>Discovers PWAD mod files (<c>PWAD</c> header) placed in <c>Documents/My Games/DoomRE/wads</c>.</summary>
    public List<AppDiscoveredWad> DiscoverPwads()
    {
        var results = new List<AppDiscoveredWad>();

        if (!Directory.Exists(userPaths.WadsDirectory))
            return results;

        foreach (var file in Directory.EnumerateFiles(userPaths.WadsDirectory).OrderBy(static f => f, StringComparer.OrdinalIgnoreCase))
        {
            if (!file.EndsWith(".wad", StringComparison.OrdinalIgnoreCase))
                continue;

            var fullPath = Path.GetFullPath(file);

            if (HasWadMagic(fullPath, "PWAD"u8))
                results.Add(new(Path.GetFileName(file), fullPath, "My Games"));
        }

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

    /// <summary>Resolves the active IWAD path from <paramref name="options"/>, My Games, or Steam.</summary>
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
        error = $"No DOOM IWAD found. Install DOOM + DOOM II on Steam, drop a .wad into '{userPaths.WadsDirectory}', or pass -iwad <path>.";
        return false;
    }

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

    /// <summary>Returns ordered WAD search directories and source group tags across My Games and Steam.</summary>
    public List<(string Dir, string Group)> GetSearchDirectories() => EnumerateSearchDirectories();

    private List<(string Dir, string Group)> EnumerateSearchDirectories()
    {
        var dirs = new List<(string, string)>();
        AddIfExists(userPaths.WadsDirectory, "My Games", dirs);
        AddIfExists(userPaths.RootDirectory, "My Games", dirs);
        AddSteamDirectories(dirs);
        return dirs;
    }

    private static void AddSteamDirectories(List<(string, string)> dirs)
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var steamRoot in CollectSteamRoots())
            AddSteamLibraryPaths(steamRoot, libraries);

        foreach (var library in libraries)
            AddSteamGameDirs(Path.Combine(library, "steamapps", "common"), dirs);
    }

    private static List<string> CollectSteamRoots()
    {
        var roots = new List<string>();

        if (OperatingSystem.IsWindows())
        {
            var reg = Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

            if (!string.IsNullOrWhiteSpace(reg) && Directory.Exists(reg))
                roots.Add(reg);

            var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");

            if (Directory.Exists(fallback))
                roots.Add(fallback);

            return roots;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (OperatingSystem.IsMacOS())
        {
            var macSteam = Path.Combine(home, "Library", "Application Support", "Steam");

            if (Directory.Exists(macSteam))
                roots.Add(macSteam);

            return roots;
        }

        ReadOnlySpan<string> linuxPaths =
        [
            Path.Combine(home, ".local", "share", "Steam"),
            Path.Combine(home, ".steam", "steam"),
            Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
        ];

        foreach (var path in linuxPaths)
        {
            if (Directory.Exists(path))
                roots.Add(path);
        }

        return roots;
    }

    private static void AddSteamLibraryPaths(string steamRoot, HashSet<string> libraries)
    {
        libraries.Add(Path.GetFullPath(steamRoot));
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");

        if (!File.Exists(vdf))
            return;

        foreach (var line in File.ReadLines(vdf))
        {
            var field = line.Trim();

            if (!field.StartsWith("\"path\"", StringComparison.Ordinal))
                continue;

            var value = field[6..].Trim();

            if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
                continue;

            var library = value[1..^1].Replace(@"\\", @"\");

            if (Directory.Exists(library))
                libraries.Add(Path.GetFullPath(library));
        }
    }

    private static void AddSteamGameDirs(string common, List<(string, string)> dirs)
    {
        if (!Directory.Exists(common))
            return;

        var ultimate = Path.Combine(common, "Ultimate Doom");
        AddIfExists(Path.Combine(ultimate, "base"), "Steam Classic", dirs);
        AddIfExists(Path.Combine(ultimate, "base", "doom2"), "Steam Classic", dirs);
        AddIfExists(Path.Combine(ultimate, "base", "plutonia"), "Steam Classic", dirs);
        AddIfExists(Path.Combine(ultimate, "base", "tnt"), "Steam Classic", dirs);
        AddIfExists(Path.Combine(common, "Doom 2", "base"), "Steam Classic", dirs);
        AddIfExists(Path.Combine(common, "Final Doom", "base"), "Steam Classic", dirs);
        AddIfExists(Path.Combine(ultimate, "rerelease"), "Steam Rerelease", dirs);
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

    private static void AddIfExists(string path, string group, List<(string, string)> dirs)
    {
        if (Directory.Exists(path))
            dirs.Add((path, group));
    }
}

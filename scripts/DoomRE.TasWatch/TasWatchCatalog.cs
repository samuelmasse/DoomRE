namespace DoomRE;

/// <summary>Discovers full-game DSDA TAS demos, custom <c>.lmp</c> files in <c>out/tas</c>, and matching IWADs.</summary>
[App]
public class TasWatchCatalog(AppInstallation installation)
{
    private static readonly TasEntry[] BuiltInSuite =
    [
        new(
            "DOOM II 32-Map All-Levels TAS",
            "DOOM2.WAD",
            "30uv1402.lmp",
            "DOOM2.WAD | 32 maps | 14:02 | 32,341 tics",
            "https://dsdarchive.com/files/demos/doom2/26828/lvallx1402.zip",
            32341,
            211),
        new(
            "DOOM II 30-Map Speed TAS",
            "DOOM2.WAD",
            "30uvx942.lmp",
            "DOOM2.WAD | 30 maps | 9:42 | 22,819 tics",
            "https://dsdarchive.com/files/demos/doom2/61716/30uvx942.zip",
            22819,
            54),
        new(
            "Ultimate DOOM Episode 1 TAS",
            "DOOM.WAD",
            "ep1x308.lmp",
            "DOOM.WAD | E1M1-E1M8 | 3:08 | 9,272 tics",
            "https://dsdarchive.com/files/demos/doom/53403/ep1x308.zip",
            9272,
            221),
        new(
            "Ultimate DOOM Episode 2 TAS",
            "DOOM.WAD",
            "ep2x228.lmp",
            "DOOM.WAD | E2M1-E2M8 | 2:28 | 7,721 tics",
            "https://dsdarchive.com/files/demos/doom/58588/ep2x228.zip",
            7721,
            155),
        new(
            "Ultimate DOOM Episode 3 TAS",
            "DOOM.WAD",
            "e3dq-255.lmp",
            "DOOM.WAD | E3M1-E3M8 | 2:55 | 9,605 tics",
            "https://dsdarchive.com/files/demos/doom/43820/ep3x255.zip",
            9605,
            61),
        new(
            "Ultimate DOOM Episode 4 TAS",
            "DOOM.WAD",
            "e4dq-215.lmp",
            "DOOM.WAD | E4M1-E4M8 | 2:15 | 8,276 tics",
            "https://dsdarchive.com/files/demos/doom/43906/ep4x215.zip",
            8276,
            76),
    ];

    private readonly string tasDirectory = ResolveTasDirectory();

    /// <summary>Gets the resolved local TAS cache directory (<c>out/tas</c> or <c>DOOMRE_TAS_DIR</c>).</summary>
    public string TasDirectory => tasDirectory;

    /// <summary>Builds the full list of built-in DSDA TASes plus any custom <c>.lmp</c> files in <see cref="TasDirectory"/>.</summary>
    public List<TasEntry> LoadEntries()
    {
        List<TasEntry> entries = [.. BuiltInSuite];
        var known = new HashSet<string>(BuiltInSuite.Select(static e => e.FileName), StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(tasDirectory))
        {
            foreach (var file in Directory.GetFiles(tasDirectory, "*.lmp").OrderBy(static f => f, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(file);

                if (known.Contains(name))
                    continue;

                var demo = WadDemo.Parse(File.ReadAllBytes(file));
                var iwad = demo.Map > 9 ? "DOOM2.WAD" : "DOOM.WAD";
                var startTag = iwad == "DOOM2.WAD" ? $"MAP{demo.Map:00}" : $"E{demo.Episode}M{demo.Map}";
                entries.Add(new(
                    Path.GetFileNameWithoutExtension(name),
                    iwad,
                    name,
                    $"{iwad} | {startTag} | {demo.Tics.Length:N0} tics (custom)",
                    null,
                    0,
                    0));
            }
        }

        return entries;
    }

    /// <summary>Gets the full filesystem path for <paramref name="entry"/>.</summary>
    public string GetDemoPath(TasEntry entry) => Path.Combine(tasDirectory, entry.FileName);

    /// <summary>Checks whether <paramref name="entry"/> is already cached locally on disk.</summary>
    public bool IsCached(TasEntry entry) => File.Exists(GetDemoPath(entry));

    /// <summary>Finds the installed classic IWAD matching <paramref name="iwadFileName"/>, if available.</summary>
    public string? FindIwadPath(string iwadFileName)
    {
        foreach (var wad in installation.DiscoverClassicIwads())
        {
            if (wad.FileName.Equals(iwadFileName, StringComparison.OrdinalIgnoreCase))
                return wad.FullPath;
        }

        foreach (var wad in installation.DiscoverIwads())
        {
            if (wad.FileName.Equals(iwadFileName, StringComparison.OrdinalIgnoreCase))
                return wad.FullPath;
        }

        return null;
    }

    /// <summary>Ensures <paramref name="entry"/> is present on disk, downloading it from DSDA when missing.</summary>
    public bool TryEnsureDemo(TasEntry entry, out string lmpPath, out string error)
    {
        lmpPath = GetDemoPath(entry);

        if (File.Exists(lmpPath))
        {
            error = string.Empty;
            return true;
        }

        if (string.IsNullOrWhiteSpace(entry.ArchiveUrl))
        {
            error = $"Demo file '{lmpPath}' was not found.";
            return false;
        }

        return TryDownloadDemo(entry.ArchiveUrl, entry.FileName, lmpPath, out error);
    }

    private bool TryDownloadDemo(string archiveUrl, string fileName, string targetPath, out string error)
    {
        try
        {
            Directory.CreateDirectory(tasDirectory);
            using var client = new HttpClient();
            var zipBytes = client.GetByteArrayAsync(archiveUrl).GetAwaiter().GetResult();
            using var ms = new MemoryStream(zipBytes);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

            foreach (var item in zip.Entries)
            {
                if (!string.Equals(Path.GetFileName(item.FullName), fileName, StringComparison.OrdinalIgnoreCase))
                    continue;

                using var src = item.Open();
                using var dst = File.Create(targetPath);
                src.CopyTo(dst);
                error = string.Empty;
                return true;
            }

            error = $"DSDA archive did not contain '{fileName}'.";
            return false;
        }
        catch (Exception ex)
        {
            error = $"Download failed: {ex.Message}";
            return false;
        }
    }

    private static string ResolveTasDirectory()
    {
        var env = Environment.GetEnvironmentVariable("DOOMRE_TAS_DIR");

        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env.Trim());

        var root = FindRepoRoot(Environment.CurrentDirectory) ?? FindRepoRoot(AppContext.BaseDirectory);
        return root != null ? Path.Combine(root, "out", "tas") : Path.GetFullPath(Path.Combine("out", "tas"));
    }

    private static string? FindRepoRoot(string start)
    {
        var cur = new DirectoryInfo(Path.GetFullPath(start));

        while (cur != null)
        {
            if (Directory.Exists(Path.Combine(cur.FullName, ".git")) || File.Exists(Path.Combine(cur.FullName, ".git")))
                return cur.FullName;

            cur = cur.Parent;
        }

        return null;
    }
}

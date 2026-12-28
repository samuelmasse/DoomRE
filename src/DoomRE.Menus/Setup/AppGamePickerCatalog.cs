namespace DoomRE;

/// <summary>Path formatting, diff checks, and lightweight PWAD target detection for <see cref="GamePickerState"/>.</summary>
public static class AppGamePickerCatalog
{
    private const int WadHeaderSize = 12;
    private const int DirectoryEntrySize = 16;

    /// <summary>Groups discovered IWADs into My Games and Steam buckets with prepared rows.</summary>
    public static (List<AppGamePickerGroup> Groups, List<AppGamePickerRow> Rows) BuildGroupsAndRows(
        List<AppDiscoveredWad> discovered,
        int maxLocationLength)
    {
        List<AppDiscoveredWad> configured = [];
        List<AppDiscoveredWad> userData = [];
        List<AppDiscoveredWad> steam = [];

        foreach (var wad in discovered)
        {
            if (wad.SourceGroup.StartsWith("Steam", StringComparison.OrdinalIgnoreCase))
                steam.Add(wad);
            else if (wad.SourceGroup.StartsWith("GameData", StringComparison.OrdinalIgnoreCase))
                configured.Add(wad);
            else userData.Add(wad);
        }

        List<AppGamePickerGroup> groups = [];
        List<AppGamePickerRow> rows = [];
        AppendGroup(groups, rows, "Configured GameData", configured, maxLocationLength);
        AppendGroup(groups, rows, "My Games / GameData", userData, maxLocationLength);
        AppendGroup(groups, rows, "Found in Steam", steam, maxLocationLength);
        return (groups, rows);
    }

    /// <summary>Opens <paramref name="directory"/> in the host OS file manager.</summary>
    public static void OpenDirectory(string directory)
    {
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(directory) { UseShellExecute = true }
            : OperatingSystem.IsMacOS()
                ? new ProcessStartInfo("open", directory) { UseShellExecute = false }
                : new ProcessStartInfo("xdg-open", directory) { UseShellExecute = false };
        using var _ = Process.Start(startInfo);
    }

    private static void AppendGroup(
        List<AppGamePickerGroup> groups,
        List<AppGamePickerRow> rows,
        string label,
        List<AppDiscoveredWad> wads,
        int maxLocationLength)
    {
        if (wads.Count == 0)
            return;

        var groupIndex = groups.Count;
        groups.Add(new(label, BuildLocationLabel(wads, maxLocationLength)));

        foreach (var wad in wads)
            rows.Add(new(wad, AppInstallation.GetDisplayTitle(wad.FileName), groupIndex));
    }

    /// <summary>Builds prepared mod rows with detected DOOM / DOOM II target hints.</summary>
    public static List<AppGamePickerMod> BuildModRows(List<AppDiscoveredWad> pwads)
    {
        List<AppGamePickerMod> result = [];

        foreach (var pwad in pwads)
            result.Add(new(pwad, DetectPwadTarget(pwad.FullPath)));

        return result;
    }

    /// <summary>Computes a compact common directory label for <paramref name="wads"/>.</summary>
    public static string BuildLocationLabel(List<AppDiscoveredWad> wads, int maxLength)
    {
        if (wads.Count == 0)
            return string.Empty;

        return ShortenPath(FindCommonDirectory(wads), maxLength);
    }

    /// <summary>Inspects a PWAD directory to infer whether its maps target <c>DOOM</c> or <c>DOOM II</c>.</summary>
    public static string DetectPwadTarget(string fullPath)
    {
        var info = new FileInfo(fullPath);

        if (!info.Exists || info.Length < WadHeaderSize)
            return string.Empty;

        using var fs = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Span<byte> header = stackalloc byte[WadHeaderSize];

        if (fs.Read(header) != WadHeaderSize)
            return string.Empty;

        var lumpCount = BinaryPrimitives.ReadInt32LittleEndian(header[4..8]);
        var dirOffset = BinaryPrimitives.ReadInt32LittleEndian(header[8..12]);

        if (lumpCount <= 0 || dirOffset < WadHeaderSize || dirOffset + (long)lumpCount * DirectoryEntrySize > info.Length)
            return string.Empty;

        fs.Position = dirOffset;
        Span<byte> entry = stackalloc byte[DirectoryEntrySize];
        var hasDoom1 = false;
        var hasDoom2 = false;

        for (var i = 0; i < lumpCount; i++)
        {
            if (fs.Read(entry) != DirectoryEntrySize)
                break;

            var name = entry[8..16];

            if (IsEpisodeMapName(name))
                hasDoom1 = true;
            else if (IsCommercialMapName(name))
                hasDoom2 = true;

            if (hasDoom1 && hasDoom2)
                return string.Empty;
        }

        if (hasDoom1)
            return "DOOM";

        return hasDoom2 ? "DOOM II" : string.Empty;
    }

    /// <summary>Checks whether <paramref name="current"/> matches the full paths of <paramref name="next"/>.</summary>
    public static bool SameRowPaths(List<AppGamePickerRow> current, List<AppDiscoveredWad> next)
    {
        if (current.Count != next.Count)
            return false;

        for (var i = 0; i < current.Count; i++)
        {
            if (!string.Equals(current[i].Wad.FullPath, next[i].FullPath, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    /// <summary>Checks whether <paramref name="current"/> mod rows match the full paths of <paramref name="next"/>.</summary>
    public static bool SameModPaths(List<AppGamePickerMod> current, List<AppDiscoveredWad> next)
    {
        if (current.Count != next.Count)
            return false;

        for (var i = 0; i < current.Count; i++)
        {
            if (!string.Equals(current[i].Wad.FullPath, next[i].FullPath, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool IsEpisodeMapName(ReadOnlySpan<byte> name) =>
        ToUpperAscii(name[0]) == (byte)'E'
        && name[1] is >= (byte)'1' and <= (byte)'4'
        && ToUpperAscii(name[2]) == (byte)'M'
        && name[3] is >= (byte)'1' and <= (byte)'9'
        && name[4] == 0;

    private static bool IsCommercialMapName(ReadOnlySpan<byte> name) =>
        ToUpperAscii(name[0]) == (byte)'M'
        && ToUpperAscii(name[1]) == (byte)'A'
        && ToUpperAscii(name[2]) == (byte)'P'
        && name[3] is >= (byte)'0' and <= (byte)'9'
        && name[4] is >= (byte)'0' and <= (byte)'9'
        && name[5] == 0;

    private static byte ToUpperAscii(byte b) =>
        b is >= (byte)'a' and <= (byte)'z' ? (byte)(b - 32) : b;

    private static string FindCommonDirectory(List<AppDiscoveredWad> wads)
    {
        var common = Path.GetDirectoryName(wads[0].FullPath) ?? string.Empty;

        for (var i = 1; i < wads.Count; i++)
        {
            var dir = Path.GetDirectoryName(wads[i].FullPath) ?? string.Empty;

            while (!string.IsNullOrEmpty(common) && !IsSameOrChildDirectory(dir, common))
                common = Path.GetDirectoryName(common) ?? string.Empty;
        }

        return common;
    }

    private static bool IsSameOrChildDirectory(string candidate, string ancestor)
    {
        if (string.Equals(candidate, ancestor, StringComparison.OrdinalIgnoreCase))
            return true;

        var prefix = ancestor.EndsWith(Path.DirectorySeparatorChar) || ancestor.EndsWith(Path.AltDirectorySeparatorChar)
            ? ancestor
            : ancestor + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string ShortenPath(string path, int maxLength)
    {
        if (path.Length <= maxLength)
            return path;

        var sep = Path.DirectorySeparatorChar;
        var root = Path.GetPathRoot(path) ?? string.Empty;
        var tail = Path.GetFileName(path);
        var parent = Path.GetDirectoryName(path);
        var parentName = string.IsNullOrEmpty(parent) ? string.Empty : Path.GetFileName(parent);
        var suffix = string.IsNullOrEmpty(parentName) ? tail : $"{parentName}{sep}{tail}";
        var compact = $"{root}...{sep}{suffix}";
        return compact.Length <= maxLength ? compact : $"...{sep}{tail}";
    }
}

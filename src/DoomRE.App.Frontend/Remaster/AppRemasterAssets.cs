using System.Security.Cryptography;

namespace DoomRE;

/// <summary>Discovers and lazily loads Steam DOOM + DOOM II remaster music (<c>extras.wad</c>), secret SFX, and widescreen artwork.</summary>
[App]
public class AppRemasterAssets(AppInstallation installation, AppWadContent wadContent)
{
    private static readonly string[] WidescreenLumps =
    [
        "TITLEPIC", "INTERPIC", "WIMAP0", "WIMAP1", "WIMAP2",
        "CREDIT", "HELP", "HELP1", "VICTORY2", "ENDPIC", "BOSSBACK", "STBAR",
    ];

    private readonly Dictionary<string, TrackMapping> tracksBySha1 = [];
    private readonly Dictionary<string, float> volumesBySha1 = [];
    private readonly Dictionary<string, WadPatch> widescreenPatches = [];
    private LazyWadIndex? extrasIndex;
    private bool extrasScanned;

    /// <summary>Gets whether remastered Ogg Vorbis tracks from <c>extras.wad</c> are available.</summary>
    public bool HasExtrasMusic => extrasIndex != null && tracksBySha1.Count > 0;
    /// <summary>Gets the number of SHA-1 track mappings parsed from <c>TRAKINFO</c>.</summary>
    public int TrackCount => tracksBySha1.Count;
    /// <summary>Gets the active Modern-mode widescreen remaster patches (already filtered for PWAD overrides).</summary>
    public IReadOnlyDictionary<string, WadPatch> WidescreenPatches => widescreenPatches;

    /// <summary>Scans My Games and Steam Rerelease directories once for <c>extras.wad</c> and parses its <c>TRAKINFO</c> manifests.</summary>
    public void InitializeExtras()
    {
        if (extrasScanned)
            return;

        extrasScanned = true;
        var path = FindExtrasWadPath();

        if (string.IsNullOrEmpty(path))
            return;

        var index = LazyWadIndex.TryOpen(path);

        if (index == null)
            return;

        extrasIndex = index;

        foreach (var raw in index.ReadAllLumps("TRAKINFO"))
            ParseTrakInfo(Encoding.UTF8.GetString(raw));
    }

    /// <summary>Loads non-PWAD-overridden widescreen graphics from a matching Steam Rerelease IWAD for Modern mode.</summary>
    public void ReloadForActiveWad()
    {
        widescreenPatches.Clear();

        if (!wadContent.IsLoaded)
            return;

        var iwadFile = Path.GetFileName(wadContent.IwadPath);
        var rereleasePath = FindMatchingRereleaseIwad(iwadFile);

        if (string.IsNullOrEmpty(rereleasePath))
            return;

        var index = LazyWadIndex.TryOpen(rereleasePath);

        if (index == null)
            return;

        foreach (var name in WidescreenLumps)
        {
            var activeIdx = wadContent.Archive.FindLump(name);

            if (activeIdx >= 0 && wadContent.Archive.GetEntry(activeIdx).SourceFileIndex > 0)
                continue;

            var bytes = index.ReadLump(name);

            if (bytes == null || bytes.Length < 12)
                continue;

            var patch = WadPatch.Parse(bytes);

            if (patch.Width > AppFrameBuffer.DefaultWidth && patch.Height > 0)
                widescreenPatches[name] = patch;
        }
    }

    /// <summary>Returns a Modern-mode widescreen remaster patch for <paramref name="lumpName"/> if active and not overridden by a PWAD.</summary>
    public WadPatch? TryGetWidescreenPatch(string lumpName) =>
        widescreenPatches.TryGetValue(lumpName.ToUpperInvariant(), out var patch) ? patch : null;

    /// <summary>Reads an auxiliary lump (such as <c>DSSECRET</c>) from <c>extras.wad</c>, or returns null if absent.</summary>
    public byte[]? TryReadExtrasLump(string lumpName) => extrasIndex?.ReadLump(lumpName);

    /// <summary>Resolves a remastered IDKFA or SC-55 Ogg Vorbis lump matching <paramref name="sourceMusBytes"/> by SHA-1.</summary>
    public bool TryResolveMusicOgg(
        ReadOnlySpan<byte> sourceMusBytes,
        bool preferRemix,
        out byte[] oggBytes,
        out float volumeGain,
        out string resolvedLump)
    {
        oggBytes = [];
        volumeGain = 1f;
        resolvedLump = string.Empty;

        if (extrasIndex == null || sourceMusBytes.Length == 0)
            return false;

        Span<byte> hash = stackalloc byte[20];
        SHA1.HashData(sourceMusBytes, hash);
        var shaKey = Convert.ToHexStringLower(hash);

        if (!tracksBySha1.TryGetValue(shaKey, out var mapping))
            return false;

        var target = preferRemix && !string.IsNullOrEmpty(mapping.RemixLump)
            ? mapping.RemixLump
            : mapping.MidiLump;

        if (string.IsNullOrEmpty(target))
            return false;

        var data = extrasIndex.ReadLump(target);

        if (data == null && preferRemix && !string.IsNullOrEmpty(mapping.MidiLump) && target != mapping.MidiLump)
        {
            target = mapping.MidiLump;
            data = extrasIndex.ReadLump(target);
        }

        if (data == null || data.Length < 4 || !IsOggHeader(data))
            return false;

        SHA1.HashData(data, hash);
        var oggSha = Convert.ToHexStringLower(hash);
        volumeGain = volumesBySha1.TryGetValue(oggSha, out var gain) ? Math.Clamp(gain, 0.25f, 2.5f) : 1f;
        oggBytes = data;
        resolvedLump = target;
        return true;
    }

    private string? FindExtrasWadPath()
    {
        foreach (var (dir, group) in installation.GetSearchDirectories())
        {
            if (group is not ("GameData" or "GameData Rerelease" or "UserData" or "Steam Rerelease"))
                continue;

            var found = FindFileCaseInsensitive(dir, "extras.wad");

            if (found != null)
                return found;
        }

        return null;
    }

    private string? FindMatchingRereleaseIwad(string fileName)
    {
        var canonical = fileName.Equals("DOOMU.WAD", StringComparison.OrdinalIgnoreCase) ? "DOOM.WAD" : fileName;

        foreach (var (dir, group) in installation.GetSearchDirectories())
        {
            if (!group.EndsWith("Rerelease", StringComparison.OrdinalIgnoreCase))
                continue;

            var found = FindFileCaseInsensitive(dir, canonical);

            if (found != null)
                return found;
        }

        return null;
    }

    private static string? FindFileCaseInsensitive(string dir, string targetFileName)
    {
        if (!Directory.Exists(dir))
            return null;

        foreach (var file in Directory.EnumerateFiles(dir))
        {
            if (Path.GetFileName(file).Equals(targetFileName, StringComparison.OrdinalIgnoreCase))
                return Path.GetFullPath(file);
        }

        return null;
    }

    private void ParseTrakInfo(string text)
    {
        string? currentSha = null;
        string? midi = null;
        string? remix = null;
        float? volume = null;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = StripLineComment(rawLine).Trim();

            if (line.Length == 0)
                continue;

            if (line[0] == '}')
            {
                CommitTrakEntry(currentSha, midi, remix, volume);
                currentSha = null;
                midi = null;
                remix = null;
                volume = null;
                continue;
            }

            if (!TryParseQuotedPair(line, out var key, out var value))
                continue;

            if (currentSha == null && key.Length == 40)
                currentSha = key;
            else if (key.Equals("MIDI", StringComparison.OrdinalIgnoreCase))
                midi = value;
            else if (key.Equals("Remixed", StringComparison.OrdinalIgnoreCase))
                remix = value;
            else if (key.Equals("volume", StringComparison.OrdinalIgnoreCase)
                && float.TryParse(value, CultureInfo.InvariantCulture, out var parsedVol))
                volume = parsedVol;
        }
    }

    private void CommitTrakEntry(string? sha, string? midi, string? remix, float? volume)
    {
        if (string.IsNullOrEmpty(sha))
            return;

        var key = sha.ToLowerInvariant();

        if (!string.IsNullOrEmpty(midi) || !string.IsNullOrEmpty(remix))
            tracksBySha1[key] = new(midi ?? string.Empty, remix ?? string.Empty);

        if (volume.HasValue)
            volumesBySha1[key] = volume.Value;
    }

    private static string StripLineComment(string line)
    {
        var idx = line.IndexOf("//", StringComparison.Ordinal);
        return idx >= 0 ? line[..idx] : line;
    }

    private static bool TryParseQuotedPair(string line, out string key, out string value)
    {
        key = string.Empty;
        value = string.Empty;
        var kStart = line.IndexOf('"');

        if (kStart < 0)
            return false;

        var kEnd = line.IndexOf('"', kStart + 1);

        if (kEnd <= kStart)
            return false;

        key = line[(kStart + 1)..kEnd];
        var colon = line.IndexOf(':', kEnd + 1);

        if (colon < 0)
            return false;

        var vStart = line.IndexOf('"', colon + 1);

        if (vStart < 0)
            return true;

        var vEnd = line.IndexOf('"', vStart + 1);

        if (vEnd > vStart)
            value = line[(vStart + 1)..vEnd];

        return true;
    }

    private static bool IsOggHeader(ReadOnlySpan<byte> data) =>
        data[0] == (byte)'O' && data[1] == (byte)'g' && data[2] == (byte)'g' && data[3] == (byte)'S';

    private readonly record struct TrackMapping(string MidiLump, string RemixLump);
}

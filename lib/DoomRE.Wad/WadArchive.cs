namespace DoomRE;

/// <summary>Loaded stack of one IWAD and optional PWAD/lump overrides with namespace indexing.</summary>
public class WadArchive
{
    private const int HeaderSize = 12;
    private const int DirectoryEntrySize = 16;

    private readonly List<byte[]> sourceFiles = [];
    private readonly List<string> sourcePaths = [];
    private readonly List<WadLumpRecord> lumps = [];
    private readonly Dictionary<string, int> lastByName = [];

    /// <summary>Gets the number of lumps across the loaded archive stack.</summary>
    public int LumpCount => lumps.Count;
    /// <summary>Gets the number of source files loaded into this archive.</summary>
    public int SourceFileCount => sourceFiles.Count;

    /// <summary>Loads an IWAD and zero or more PWAD or single-lump files in order.</summary>
    public static WadArchive Load(string iwadPath, ReadOnlySpan<string> pwadPaths)
    {
        var archive = new WadArchive();
        archive.AddFile(iwadPath);

        foreach (var path in pwadPaths)
            archive.AddFile(path);

        return archive;
    }

    /// <summary>Loads a single IWAD file.</summary>
    public static WadArchive Load(string iwadPath) => Load(iwadPath, []);

    /// <summary>Appends a WAD archive or single-lump file to the top of the override stack.</summary>
    public void AddFile(string filePath)
    {
        var data = File.ReadAllBytes(filePath);
        var fileIndex = sourceFiles.Count;
        sourceFiles.Add(data);
        sourcePaths.Add(filePath);

        if (data.Length >= HeaderSize && IsWadHeader(data))
            ParseWadDirectory(data, fileIndex, filePath);
        else AddSingleLump(data, fileIndex, filePath);
    }

    /// <summary>Gets metadata for lump <paramref name="index"/>.</summary>
    public WadLumpEntry GetEntry(int index)
    {
        var rec = lumps[index];
        return new(index, rec.Name, rec.Size, rec.FileIndex, rec.IsPwad);
    }

    /// <summary>Gets the raw bytes for lump <paramref name="index"/>.</summary>
    public ReadOnlySpan<byte> GetBytes(int index)
    {
        var rec = lumps[index];
        return sourceFiles[rec.FileIndex].AsSpan(rec.Offset, rec.Size);
    }

    /// <summary>Gets the source path for source file <paramref name="fileIndex"/>.</summary>
    public string GetSourcePath(int fileIndex) => sourcePaths[fileIndex];

    /// <summary>Finds the highest-priority lump index matching <paramref name="name"/>, or -1 if absent.</summary>
    public int FindLump(string name) =>
        lastByName.TryGetValue(name.ToUpperInvariant(), out var index) ? index : -1;

    /// <summary>Returns the highest-priority lump index matching <paramref name="name"/> or throws.</summary>
    public int GetLump(string name)
    {
        var index = FindLump(name);

        if (index < 0)
            throw new KeyNotFoundException($"WAD lump '{name}' not found.");

        return index;
    }

    /// <summary>Finds the highest-priority lump bytes matching <paramref name="name"/>.</summary>
    public ReadOnlySpan<byte> GetLumpBytes(string name) => GetBytes(GetLump(name));

    /// <summary>Returns ordered unique lump indices inside a marker namespace such as F_START..F_END.</summary>
    public List<int> CollectNamespace(string startMarker, string altStartMarker, string endMarker, string altEndMarker)
    {
        var orderedNames = new List<string>();
        var latestByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var inside = false;

        for (var i = 0; i < lumps.Count; i++)
        {
            var name = lumps[i].Name;

            if (MatchesEither(name, startMarker, altStartMarker))
            {
                inside = true;
                continue;
            }

            if (MatchesEither(name, endMarker, altEndMarker))
            {
                inside = false;
                continue;
            }

            if (!inside || lumps[i].Size == 0)
                continue;

            if (!latestByName.ContainsKey(name))
                orderedNames.Add(name);

            latestByName[name] = i;
        }

        var result = new List<int>(orderedNames.Count);

        foreach (var name in orderedNames)
            result.Add(latestByName[name]);

        return result;
    }

    private void ParseWadDirectory(byte[] data, int fileIndex, string filePath)
    {
        var isPwad = data[0] == (byte)'P';
        var count = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4, 4));
        var tableOffset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8, 4));

        if (count < 0 || tableOffset < 0 || tableOffset + (long)count * DirectoryEntrySize > data.Length)
            throw new InvalidDataException($"Corrupt WAD directory in '{filePath}'.");

        for (var i = 0; i < count; i++)
        {
            var entryOff = tableOffset + i * DirectoryEntrySize;
            var filePos = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entryOff, 4));
            var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entryOff + 4, 4));
            var name = DecodeLumpName(data.AsSpan(entryOff + 8, 8));

            if (size < 0 || filePos < 0 || (size > 0 && filePos + (long)size > data.Length))
                throw new InvalidDataException($"Corrupt lump '{name}' bounds in '{filePath}'.");

            var index = lumps.Count;
            lumps.Add(new(name, fileIndex, filePos, size, isPwad));
            lastByName[name] = index;
        }
    }

    private void AddSingleLump(byte[] data, int fileIndex, string filePath)
    {
        var stem = Path.GetFileNameWithoutExtension(filePath).ToUpperInvariant();
        var name = stem.Length > 8 ? stem[..8] : stem;
        var index = lumps.Count;
        lumps.Add(new(name, fileIndex, 0, data.Length, true));
        lastByName[name] = index;
    }

    private static bool IsWadHeader(ReadOnlySpan<byte> data) =>
        (data[0] == (byte)'I' || data[0] == (byte)'P')
        && data[1] == (byte)'W'
        && data[2] == (byte)'A'
        && data[3] == (byte)'D';

    private static bool MatchesEither(string name, string primary, string alternate) =>
        name.Equals(primary, StringComparison.OrdinalIgnoreCase)
        || name.Equals(alternate, StringComparison.OrdinalIgnoreCase);

    /// <summary>Decodes an 8-byte null-terminated ASCII WAD lump name as uppercase.</summary>
    public static string DecodeLumpName(ReadOnlySpan<byte> raw)
    {
        var len = 0;

        while (len < raw.Length && raw[len] != 0)
            len++;

        if (len == 0)
            return string.Empty;

        Span<char> chars = stackalloc char[len];

        for (var i = 0; i < len; i++)
        {
            var b = raw[i];
            chars[i] = b >= (byte)'a' && b <= (byte)'z' ? (char)(b - 32) : (char)b;
        }

        return new(chars);
    }

    private readonly record struct WadLumpRecord(string Name, int FileIndex, int Offset, int Size, bool IsPwad);
}

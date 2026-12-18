namespace DoomRE;

/// <summary>Lightweight WAD directory index that reads individual lumps directly from disk on demand.</summary>
public class LazyWadIndex
{
    private const int HeaderSize = 12;
    private const int EntrySize = 16;

    private readonly string filePath;
    private readonly List<LumpSlice> entries;
    private readonly Dictionary<string, LumpSlice> lastByName;

    private LazyWadIndex(string filePath, List<LumpSlice> entries, Dictionary<string, LumpSlice> lastByName)
    {
        this.filePath = filePath;
        this.entries = entries;
        this.lastByName = lastByName;
    }

    /// <summary>Gets the full filesystem path of the indexed WAD archive.</summary>
    public string FilePath => filePath;
    /// <summary>Gets the number of directory entries parsed from the WAD header.</summary>
    public int LumpCount => entries.Count;

    /// <summary>Indexes a WAD directory from disk without loading lump payloads into memory.</summary>
    public static LazyWadIndex? TryOpen(string filePath)
    {
        if (!File.Exists(filePath))
            return null;

        var info = new FileInfo(filePath);

        if (info.Length < HeaderSize)
            return null;

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        Span<byte> header = stackalloc byte[HeaderSize];

        if (fs.Read(header) != HeaderSize || !IsWadHeader(header))
            return null;

        var count = BinaryPrimitives.ReadInt32LittleEndian(header[4..8]);
        var tableOffset = BinaryPrimitives.ReadInt32LittleEndian(header[8..12]);

        if (count < 0 || tableOffset < HeaderSize || tableOffset + (long)count * EntrySize > info.Length)
            return null;

        var dirBytes = new byte[count * EntrySize];
        fs.Position = tableOffset;
        fs.ReadExactly(dirBytes);

        var list = new List<LumpSlice>(count);
        var map = new Dictionary<string, LumpSlice>(count, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < count; i++)
        {
            var ofs = i * EntrySize;
            var pos = BinaryPrimitives.ReadInt32LittleEndian(dirBytes.AsSpan(ofs, 4));
            var size = BinaryPrimitives.ReadInt32LittleEndian(dirBytes.AsSpan(ofs + 4, 4));
            var name = WadArchive.DecodeLumpName(dirBytes.AsSpan(ofs + 8, 8));

            if (size < 0 || pos < 0 || (size > 0 && pos + (long)size > info.Length))
                continue;

            var slice = new LumpSlice(name, pos, size);
            list.Add(slice);

            if (!string.IsNullOrEmpty(name))
                map[name] = slice;
        }

        return new(filePath, list, map);
    }

    /// <summary>Returns whether a lump named <paramref name="lumpName"/> exists in the WAD directory.</summary>
    public bool Contains(string lumpName) => lastByName.ContainsKey(lumpName);

    /// <summary>Reads the latest lump matching <paramref name="lumpName"/> from disk, or returns null.</summary>
    public byte[]? ReadLump(string lumpName) =>
        lastByName.TryGetValue(lumpName, out var slice) ? ReadSlice(slice) : null;

    /// <summary>Reads every lump matching <paramref name="lumpName"/> in directory order.</summary>
    public List<byte[]> ReadAllLumps(string lumpName)
    {
        var results = new List<byte[]>();

        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Name.Equals(lumpName, StringComparison.OrdinalIgnoreCase))
            {
                var data = ReadSlice(entries[i]);

                if (data != null)
                    results.Add(data);
            }
        }

        return results;
    }

    private byte[]? ReadSlice(LumpSlice slice)
    {
        if (slice.Size <= 0 || !File.Exists(filePath))
            return null;

        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);

        if (slice.Offset + (long)slice.Size > fs.Length)
            return null;

        var buffer = new byte[slice.Size];
        fs.Position = slice.Offset;
        fs.ReadExactly(buffer);
        return buffer;
    }

    private static bool IsWadHeader(ReadOnlySpan<byte> header) =>
        (header[0] == (byte)'I' || header[0] == (byte)'P')
        && header[1] == (byte)'W'
        && header[2] == (byte)'A'
        && header[3] == (byte)'D';

    private readonly record struct LumpSlice(string Name, int Offset, int Size);
}

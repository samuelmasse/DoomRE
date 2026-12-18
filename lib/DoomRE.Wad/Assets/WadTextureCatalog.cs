namespace DoomRE;

/// <summary>Catalog of composited wall textures (TEXTURE1/TEXTURE2/PNAMES) and 64x64 flats (F_START..F_END).</summary>
public class WadTextureCatalog
{
    public const int FlatSize = 64;
    public const int FlatByteCount = FlatSize * FlatSize;

    private readonly WadTexture[] textures;
    private readonly Dictionary<string, int> textureByName;
    private readonly WadFlat[] flats;
    private readonly Dictionary<string, int> flatByName;

    /// <summary>Gets the number of wall textures (index 0 is the empty placeholder).</summary>
    public int TextureCount => textures.Length;
    /// <summary>Gets the number of 64x64 flats.</summary>
    public int FlatCount => flats.Length;

    private WadTextureCatalog(
        WadTexture[] textures,
        Dictionary<string, int> textureByName,
        WadFlat[] flats,
        Dictionary<string, int> flatByName)
    {
        this.textures = textures;
        this.textureByName = textureByName;
        this.flats = flats;
        this.flatByName = flatByName;
    }

    /// <summary>Loads wall textures and flats from <paramref name="archive"/>.</summary>
    public static WadTextureCatalog Load(WadArchive archive)
    {
        var patchLumps = ReadPatchTable(archive);
        var patchCache = new Dictionary<int, WadPatch>();
        var texList = new List<WadTexture>();
        var texMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        LoadTextureLump(archive, "TEXTURE1", patchLumps, patchCache, texList, texMap);

        if (archive.FindLump("TEXTURE2") >= 0)
            LoadTextureLump(archive, "TEXTURE2", patchLumps, patchCache, texList, texMap);

        var (flatArray, flatMap) = LoadFlats(archive);
        return new([.. texList], texMap, flatArray, flatMap);
    }

    /// <summary>Gets wall texture <paramref name="index"/>.</summary>
    public WadTexture GetTexture(int index) => textures[index];

    /// <summary>Finds a wall texture index by name; returns 0 for "-" or missing names.</summary>
    public int FindTexture(string name)
    {
        if (string.IsNullOrEmpty(name) || name[0] == '-')
            return 0;

        return textureByName.TryGetValue(name, out var index) ? index : 0;
    }

    /// <summary>Gets flat <paramref name="index"/>.</summary>
    public WadFlat GetFlat(int index) => flats[index];

    /// <summary>Finds a flat index by name, or 0 if not found.</summary>
    public int FindFlat(string name) =>
        flatByName.TryGetValue(name, out var index) ? index : 0;

    /// <summary>Finds a flat index by name, or -1 if absent.</summary>
    public int TryFindFlat(string name) =>
        flatByName.TryGetValue(name, out var index) ? index : -1;

    private static int[] ReadPatchTable(WadArchive archive)
    {
        var data = archive.GetLumpBytes("PNAMES");
        var count = BinaryPrimitives.ReadInt32LittleEndian(data[0..4]);
        var lumps = new int[count];

        for (var i = 0; i < count; i++)
        {
            var patchName = WadArchive.DecodeLumpName(data.Slice(4 + i * 8, 8));
            lumps[i] = archive.FindLump(patchName);
        }

        return lumps;
    }

    private static void LoadTextureLump(
        WadArchive archive,
        string lumpName,
        int[] patchLumps,
        Dictionary<int, WadPatch> patchCache,
        List<WadTexture> texList,
        Dictionary<string, int> texMap)
    {
        var data = archive.GetLumpBytes(lumpName);
        var count = BinaryPrimitives.ReadInt32LittleEndian(data[0..4]);

        for (var i = 0; i < count; i++)
        {
            var offset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(4 + i * 4, 4));
            var texture = CompositeTexture(archive, data, offset, patchLumps, patchCache);
            var index = texList.Count;
            texList.Add(texture);
            texMap.TryAdd(texture.Name, index);
        }
    }

    private static WadTexture CompositeTexture(
        WadArchive archive,
        ReadOnlySpan<byte> data,
        int offset,
        int[] patchLumps,
        Dictionary<int, WadPatch> patchCache)
    {
        var name = WadArchive.DecodeLumpName(data.Slice(offset, 8));
        var width = Math.Max(1, (int)BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset + 12, 2)));
        var height = Math.Max(1, (int)BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset + 14, 2)));
        var patchCount = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset + 20, 2));

        var pixels = new byte[width * height];
        var mask = new byte[width * height];

        for (var p = 0; p < patchCount; p++)
        {
            var pOff = offset + 22 + p * 10;
            var originX = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pOff, 2));
            var originY = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pOff + 2, 2));
            var patchIdx = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(pOff + 4, 2));

            if (patchIdx < 0 || patchIdx >= patchLumps.Length)
                continue;

            var lumpIdx = patchLumps[patchIdx];

            if (lumpIdx < 0)
                continue;

            var patch = GetOrParsePatch(archive, lumpIdx, patchCache);
            BlitPatch(patch, originX, originY, width, height, pixels, mask);
        }

        var maskedCols = BuildMaskedColumns(width, height, pixels, mask);
        return new(name, (width, height), pixels, mask, maskedCols);
    }

    private static WadPatch GetOrParsePatch(WadArchive archive, int lumpIdx, Dictionary<int, WadPatch> cache)
    {
        if (cache.TryGetValue(lumpIdx, out var patch))
            return patch;

        patch = WadPatch.Parse(archive.GetBytes(lumpIdx));
        cache[lumpIdx] = patch;
        return patch;
    }

    private static void BlitPatch(
        WadPatch patch,
        int originX,
        int originY,
        int texWidth,
        int texHeight,
        byte[] pixels,
        byte[] mask)
    {
        for (var px = 0; px < patch.Width; px++)
        {
            var dx = originX + px;

            if (dx < 0 || dx >= texWidth)
                continue;

            var colBase = dx * texHeight;

            foreach (var post in patch.GetColumn(px))
            {
                for (var py = 0; py < post.Pixels.Length; py++)
                {
                    var dy = originY + post.TopDelta + py;

                    if (dy < 0 || dy >= texHeight)
                        continue;

                    pixels[colBase + dy] = post.Pixels[py];
                    mask[colBase + dy] = 1;
                }
            }
        }
    }

    private static WadPatchPost[][] BuildMaskedColumns(int width, int height, byte[] pixels, byte[] mask)
    {
        var columns = new WadPatchPost[width][];
        var scratch = new List<WadPatchPost>(4);

        for (var x = 0; x < width; x++)
        {
            scratch.Clear();
            var colBase = x * height;
            var y = 0;

            while (y < height)
            {
                while (y < height && mask[colBase + y] == 0)
                    y++;

                if (y >= height)
                    break;

                var start = y;

                while (y < height && mask[colBase + y] != 0)
                    y++;

                scratch.Add(new(start, pixels.AsSpan(colBase + start, y - start).ToArray()));
            }

            columns[x] = [.. scratch];
        }

        return columns;
    }

    private static (WadFlat[] Flats, Dictionary<string, int> ByName) LoadFlats(WadArchive archive)
    {
        var flatLumps = archive.CollectNamespace("F_START", "FF_START", "F_END", "FF_END");
        var list = new List<WadFlat>(flatLumps.Count);
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var lumpIdx in flatLumps)
        {
            var bytes = archive.GetBytes(lumpIdx);

            if (bytes.Length < FlatByteCount)
                continue;

            var entry = archive.GetEntry(lumpIdx);
            var index = list.Count;
            list.Add(new(entry.Name, bytes[..FlatByteCount].ToArray()));
            map[entry.Name] = index;
        }

        return ([.. list], map);
    }
}

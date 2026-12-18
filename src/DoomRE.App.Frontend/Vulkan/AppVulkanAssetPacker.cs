namespace DoomRE;

/// <summary>Packs WAD wall textures, flats, sprites, UI patches, COLORMAP, and PLAYPAL into flat GPU upload buffers.</summary>
[App]
public class AppVulkanAssetPacker(AppWadContent wadContent, AppPatchCache patchCache, AppRemasterAssets remaster)
{
    private static readonly HashSet<string> SkippedLumps =
    [
        "PLAYPAL", "COLORMAP", "ENDOOM", "GENMIDI", "DMXGUS", "DMXGUSC", "PNAMES",
        "TEXTURE1", "TEXTURE2", "THINGS", "LINEDEFS", "SIDEDEFS", "VERTEXES",
        "SEGS", "SSECTORS", "NODES", "SECTORS", "REJECT", "BLOCKMAP", "BEHAVIOR",
    ];

    /// <summary>Packs all active WAD textures, flats, sprites, and UI patches into contiguous GPU arrays.</summary>
    public PackedWadGpuAssets Pack()
    {
        var texInfos = new List<GpuTexInfo>(4096);
        var texels = new List<ushort>(4 * 1024 * 1024);
        var patchIds = new Dictionary<string, uint>(512, StringComparer.OrdinalIgnoreCase);

        PackWalls(wadContent.Textures, texInfos, texels);
        var flatBase = (uint)texInfos.Count;
        PackFlats(wadContent.Textures, texInfos, texels);
        var spriteBase = (uint)texInfos.Count;
        PackSprites(wadContent.Sprites, texInfos, texels);
        PackUiPatches(wadContent.Archive, patchCache, texInfos, texels, patchIds);

        foreach (var (name, widePatch) in remaster.WidescreenPatches)
            patchIds[name] = AppendPatch(widePatch, texInfos, texels);

        var packedWords = PackUShortPairs(texels);
        var colormapWords = PackColormapAndTranslations(wadContent.Colormap);
        var paletteWords = PackPaletteTable(wadContent.Palettes);
        return new(packedWords, [.. texInfos], colormapWords, paletteWords, flatBase, spriteBase, patchIds);
    }

    private static void PackWalls(WadTextureCatalog catalog, List<GpuTexInfo> infos, List<ushort> texels)
    {
        for (var i = 0; i < catalog.TextureCount; i++)
        {
            var tex = catalog.GetTexture(i);
            var offset = (uint)texels.Count;
            infos.Add(new(offset, (uint)tex.Width, (uint)tex.Height, GpuTexInfo.FlagColumnMajor));

            for (var x = 0; x < tex.Width; x++)
            {
                var cols = tex.GetColumnPixels(x);
                var mask = tex.GetColumnMask(x);

                for (var y = 0; y < tex.Height; y++)
                    texels.Add((ushort)(cols[y] | (mask[y] != 0 ? 0xFF00 : 0)));
            }
        }
    }

    private static void PackFlats(WadTextureCatalog catalog, List<GpuTexInfo> infos, List<ushort> texels)
    {
        for (var i = 0; i < catalog.FlatCount; i++)
        {
            var flat = catalog.GetFlat(i);
            var offset = (uint)texels.Count;
            infos.Add(new(offset, WadTextureCatalog.FlatSize, WadTextureCatalog.FlatSize, 0u));
            var pixels = flat.Pixels;

            for (var p = 0; p < pixels.Length; p++)
                texels.Add((ushort)(pixels[p] | 0xFF00));
        }
    }

    private static void PackSprites(WadSpriteCatalog sprites, List<GpuTexInfo> infos, List<ushort> texels)
    {
        for (var i = 0; i < sprites.PatchCount; i++)
            AppendPatch(sprites.GetPatch(i), infos, texels);
    }

    private static void PackUiPatches(
        WadArchive archive,
        AppPatchCache patchCache,
        List<GpuTexInfo> infos,
        List<ushort> texels,
        Dictionary<string, uint> patchIds)
    {
        var skipMask = BuildNamespaceSkipMask(archive);

        for (var i = 0; i < archive.LumpCount; i++)
        {
            var entry = archive.GetEntry(i);

            if (entry.Size < 8 || SkippedLumps.Contains(entry.Name))
                continue;

            if (skipMask[i] && !IsKnownUiPatchName(entry.Name))
                continue;

            if (entry.Name.StartsWith("DS", StringComparison.OrdinalIgnoreCase)
                || entry.Name.StartsWith("DP", StringComparison.OrdinalIgnoreCase)
                || entry.Name.StartsWith("D_", StringComparison.OrdinalIgnoreCase)
                || entry.Name.StartsWith("DEMO", StringComparison.OrdinalIgnoreCase))
                continue;

            var bytes = archive.GetBytes(i);

            if (!IsValidPatchBuffer(bytes))
                continue;

            var patch = patchCache.TryGet(entry.Name);

            if (patch == null || patch.Width <= 0 || patch.Height <= 0)
                continue;

            var id = AppendPatch(patch, infos, texels);
            patchIds[entry.Name] = id;
        }
    }

    private static uint AppendPatch(WadPatch patch, List<GpuTexInfo> infos, List<ushort> texels)
    {
        var w = Math.Max(1, patch.Width);
        var h = Math.Max(1, patch.Height);
        var offset = (uint)texels.Count;
        var id = (uint)infos.Count;
        infos.Add(new(offset, (uint)w, (uint)h, 0u));

        var count = w * h;
        var baseIdx = texels.Count;

        for (var k = 0; k < count; k++)
            texels.Add(0);

        for (var x = 0; x < patch.Width; x++)
        {
            foreach (var post in patch.GetColumn(x))
            {
                var px = post.Pixels;

                for (var j = 0; j < px.Length; j++)
                {
                    var y = post.TopDelta + j;

                    if ((uint)y < (uint)h)
                        texels[baseIdx + y * w + x] = (ushort)(px[j] | 0xFF00);
                }
            }
        }

        return id;
    }

    private static bool[] BuildNamespaceSkipMask(WadArchive archive)
    {
        var mask = new bool[archive.LumpCount];
        MarkRange(archive, mask, "S_START", "SS_START", "S_END", "SS_END");
        MarkRange(archive, mask, "F_START", "FF_START", "F_END", "FF_END");
        MarkRange(archive, mask, "P_START", "PP_START", "P_END", "PP_END");
        return mask;
    }

    private static void MarkRange(WadArchive archive, bool[] mask, string s1, string s2, string e1, string e2)
    {
        var inside = false;

        for (var i = 0; i < archive.LumpCount; i++)
        {
            var name = archive.GetEntry(i).Name;

            if (name.Equals(s1, StringComparison.OrdinalIgnoreCase) || name.Equals(s2, StringComparison.OrdinalIgnoreCase))
            {
                inside = true;
                mask[i] = true;
            }
            else if (name.Equals(e1, StringComparison.OrdinalIgnoreCase) || name.Equals(e2, StringComparison.OrdinalIgnoreCase))
            {
                mask[i] = true;
                inside = false;
            }
            else if (inside)
                mask[i] = true;
        }
    }

    private static bool IsKnownUiPatchName(string name) =>
        name.StartsWith("M_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("ST", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("WI", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("CWILV", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("BRDR_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("AMMNUM", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("HELP", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("PFUB", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("END", StringComparison.OrdinalIgnoreCase)
        || name.Equals("TITLEPIC", StringComparison.OrdinalIgnoreCase)
        || name.Equals("CREDIT", StringComparison.OrdinalIgnoreCase)
        || name.Equals("INTERPIC", StringComparison.OrdinalIgnoreCase)
        || name.Equals("BOSSBACK", StringComparison.OrdinalIgnoreCase)
        || name.Equals("VICTORY2", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidPatchBuffer(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12)
            return false;

        var width = BinaryPrimitives.ReadInt16LittleEndian(data[0..2]);
        var height = BinaryPrimitives.ReadInt16LittleEndian(data[2..4]);

        if (width <= 0 || height <= 0 || width > 1024 || height > 512)
            return false;

        var tableEnd = 8 + width * 4;

        if (tableEnd >= data.Length)
            return false;

        for (var x = 0; x < width; x++)
        {
            var colOfs = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(8 + x * 4, 4));

            if (colOfs < tableEnd || colOfs >= data.Length)
                return false;
        }

        return true;
    }

    private static uint[] PackUShortPairs(List<ushort> texels)
    {
        var wordCount = Math.Max(1, (texels.Count + 1) / 2);
        var words = new uint[wordCount];

        for (var i = 0; i < texels.Count; i += 2)
        {
            var lo = (uint)texels[i];
            var hi = i + 1 < texels.Count ? (uint)texels[i + 1] : 0u;
            words[i >> 1] = lo | (hi << 16);
        }

        return words;
    }

    private static uint[] PackColormapAndTranslations(WadColormap colormap)
    {
        const int totalRows = WadColormap.TotalMapCount + WadColormap.PlayerTranslationCount;
        var raw = new byte[totalRows * WadColormap.MapSize];

        for (var r = 0; r < WadColormap.TotalMapCount; r++)
            colormap.GetMap(r).CopyTo(raw.AsSpan(r * WadColormap.MapSize, WadColormap.MapSize));

        for (var p = 0; p < WadColormap.PlayerTranslationCount; p++)
            colormap.GetPlayerTranslation(p).CopyTo(raw.AsSpan((WadColormap.TotalMapCount + p) * WadColormap.MapSize, WadColormap.MapSize));

        var words = new uint[raw.Length / 4];
        MemoryMarshal.Cast<byte, uint>(raw).CopyTo(words);
        return words;
    }

    private static uint[] PackPaletteTable(WadPaletteSet palettes)
    {
        var rgba = palettes.BuildGpuPaletteTable();
        var words = new uint[rgba.Length / 4];
        MemoryMarshal.Cast<byte, uint>(rgba).CopyTo(words);
        return words;
    }
}

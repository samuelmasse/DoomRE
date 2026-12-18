namespace DoomRE;

/// <summary>Caches decoded WAD UI, HUD, font, and intermission <see cref="WadPatch"/> graphics by lump name.</summary>
[App]
public class AppPatchCache(AppWadContent wadContent)
{
    public const int FontStartChar = '!';
    public const int FontEndChar = '_';
    public const int FontSize = FontEndChar - FontStartChar + 1;

    private readonly Dictionary<string, WadPatch?> cache = [];
    private readonly WadPatch?[] fontPatches = new WadPatch?[FontSize];
    private bool fontLoaded;

    /// <summary>Clears cached decoded patches (for example when switching active IWADs).</summary>
    public void Clear()
    {
        cache.Clear();
        fontPatches.AsSpan().Clear();
        fontLoaded = false;
    }

    /// <summary>Returns the decoded <see cref="WadPatch"/> for <paramref name="lumpName"/>, or null if absent.</summary>
    public WadPatch? TryGet(string lumpName)
    {
        if (!wadContent.IsLoaded || string.IsNullOrEmpty(lumpName))
            return null;

        var key = lumpName.ToUpperInvariant();

        if (cache.TryGetValue(key, out var cached))
            return cached;

        var idx = wadContent.Archive.FindLump(key);
        var patch = idx >= 0 ? WadPatch.Parse(wadContent.Archive.GetBytes(idx)) : null;
        cache[key] = patch;
        return patch;
    }

    /// <summary>Returns the cached bitmap font glyph patch (<c>STCFN033..STCFN095</c>) for ASCII <paramref name="ch"/>.</summary>
    public WadPatch? GetFontGlyph(char ch)
    {
        if (!fontLoaded)
            LoadFont();

        var upper = char.ToUpperInvariant(ch);

        if (upper < FontStartChar || upper > FontEndChar)
            return null;

        return fontPatches[upper - FontStartChar];
    }

    /// <summary>Returns the cached flat pixel buffer for <paramref name="flatName"/>, or null if absent.</summary>
    public WadFlat? TryGetFlat(string flatName)
    {
        if (!wadContent.IsLoaded || wadContent.Textures.FlatCount == 0)
            return null;

        return wadContent.Textures.GetFlat(wadContent.Textures.FindFlat(flatName));
    }

    private void LoadFont()
    {
        fontLoaded = true;

        for (var i = 0; i < FontSize; i++)
        {
            var code = FontStartChar + i;
            fontPatches[i] = TryGet($"STCFN{code:000}");
        }
    }
}

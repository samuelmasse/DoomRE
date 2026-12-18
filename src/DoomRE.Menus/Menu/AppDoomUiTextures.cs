namespace DoomRE;

/// <summary>Bakes active WAD patches and STCFN glyphs into crisp nearest-neighbor <see cref="Texture"/> objects for custom DOOM AlvorKit UI.</summary>
[App]
public class AppDoomUiTextures(
    IGraphicsSession graphics,
    RootSprites rootSprites,
    AppWadContent wadContent,
    AppRemasterAssets remaster,
    AppUserSettings settings,
    AppPatchCache patches,
    AppVulkanAssets vulkanAssets,
    AppDoomText doomText)
{
    private const int SpaceWidth = 4;

    private readonly Dictionary<string, CachedPatch?> patchTextures = [];
    private readonly CachedPatch?[] fontTextures = new CachedPatch?[AppPatchCache.FontSize];
    private int cachedAssetVersion = -1;
    private int cachedGamma = -1;

    /// <summary>Computes the centered 4:3 virtual 320x200 stage origin and scale inside <paramref name="uiSize"/>.</summary>
    public static (Vec2 Origin, Vec2 Scale) GetStageLayout(Vec2 uiSize)
    {
        var w = MathF.Max(1f, uiSize.X);
        var h = MathF.Max(1f, uiSize.Y);
        var drawW = w / h > AppVulkanPresenter.ClassicDisplayAspect ? h * AppVulkanPresenter.ClassicDisplayAspect : w;
        var drawH = drawW / AppVulkanPresenter.ClassicDisplayAspect;
        var scale = new Vec2(drawW / 320f, drawH / 200f);
        return (((w - drawW) * 0.5f, (h - drawH) * 0.5f), scale);
    }

    /// <summary>Gets a cached crisp RGBA texture for WAD patch <paramref name="lumpName"/>, or null if absent.</summary>
    public Texture? GetPatchTexture(string lumpName) => ResolvePatch(lumpName)?.Texture;

    /// <summary>Gets the source pixel size and draw origin offset of WAD patch <paramref name="lumpName"/>.</summary>
    public (Vec2 Size, Vec2 Offset) GetPatchMetrics(string lumpName)
    {
        var p = remaster.TryGetWidescreenPatch(lumpName) ?? patches.TryGet(lumpName);
        return p != null ? ((p.Width, p.Height), (p.Offset.X, p.Offset.Y)) : (Vec2.Zero, Vec2.Zero);
    }

    /// <summary>Measures pixel width of <paramref name="text"/> in DOOM's <c>STCFN</c> bitmap font.</summary>
    public float MeasureTextWidth(ReadOnlySpan<char> text) => doomText.MeasureWidth(text);

    /// <summary>Draws single-line <c>STCFN</c> bitmap text directly into the active <see cref="SpriteBatchWriter"/>.</summary>
    public void DrawBitmapText(Vec2 originPx, ReadOnlySpan<char> text, Vec2 scale, Vec4 tint)
    {
        EnsureCacheFresh();
        var cx = originPx.X;

        foreach (var ch in text)
        {
            if (ch == '\n')
                break;

            if (ch == ' ')
            {
                cx += SpaceWidth * scale.X;
                continue;
            }

            var glyph = ResolveGlyph(ch);

            if (glyph == null)
            {
                cx += SpaceWidth * scale.X;
                continue;
            }

            var gx = cx - glyph.Value.Offset.X * scale.X;
            var gy = originPx.Y - glyph.Value.Offset.Y * scale.Y;
            var gs = new Vec2(glyph.Value.Size.X * scale.X, glyph.Value.Size.Y * scale.Y);
            rootSprites.Batch.Draw(glyph.Value.Texture, (gx, gy), gs, tint);
            cx += glyph.Value.Size.X * scale.X;
        }
    }

    /// <summary>Draws multiline <c>STCFN</c> bitmap text directly into the active <see cref="SpriteBatchWriter"/>.</summary>
    public void DrawMultilineBitmapText(Vec2 originPx, ReadOnlySpan<char> text, float lineHeight, Vec2 scale, Vec4 tint)
    {
        var cy = originPx.Y;
        var start = 0;

        for (var i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] != '\n')
                continue;

            DrawBitmapText((originPx.X, cy), text[start..i], scale, tint);
            cy += lineHeight * scale.Y;
            start = i + 1;
        }
    }

    /// <summary>Disposes all baked UI patch and font textures.</summary>
    public void Clear()
    {
        foreach (var entry in patchTextures.Values)
            entry?.Texture.Dispose();

        patchTextures.Clear();

        for (var i = 0; i < fontTextures.Length; i++)
        {
            fontTextures[i]?.Texture.Dispose();
            fontTextures[i] = null;
        }

        cachedAssetVersion = -1;
        cachedGamma = -1;
    }

    private void EnsureCacheFresh()
    {
        if (cachedAssetVersion == vulkanAssets.Version && cachedGamma == settings.GammaLevel)
            return;

        Clear();
        cachedAssetVersion = vulkanAssets.Version;
        cachedGamma = settings.GammaLevel;
    }

    private CachedPatch? ResolvePatch(string lumpName)
    {
        EnsureCacheFresh();

        if (!wadContent.IsLoaded || string.IsNullOrEmpty(lumpName))
            return null;

        var key = lumpName.ToUpperInvariant();

        if (patchTextures.TryGetValue(key, out var cached))
            return cached;

        var patch = remaster.TryGetWidescreenPatch(key) ?? patches.TryGet(key);
        CachedPatch? baked = patch != null && patch.Width > 0 && patch.Height > 0 ? BakePatch(patch) : null;
        patchTextures[key] = baked;
        return baked;
    }

    private CachedPatch? ResolveGlyph(char ch)
    {
        var upper = char.ToUpperInvariant(ch);

        if (upper < AppPatchCache.FontStartChar || upper > AppPatchCache.FontEndChar)
            return null;

        var idx = upper - AppPatchCache.FontStartChar;

        if (fontTextures[idx] != null)
            return fontTextures[idx];

        var patch = patches.GetFontGlyph(upper);

        if (patch == null || patch.Width <= 0 || patch.Height <= 0)
            return null;

        var baked = BakePatch(patch);
        fontTextures[idx] = baked;
        return baked;
    }

    private CachedPatch BakePatch(WadPatch patch)
    {
        var w = patch.Width;
        var h = patch.Height;
        var rgba = new byte[w * h * 4];
        var palettes = wadContent.Palettes;
        var gamma = settings.GammaLevel;

        for (var x = 0; x < w; x++)
        {
            foreach (var post in patch.GetColumn(x))
            {
                var px = post.Pixels;

                for (var j = 0; j < px.Length; j++)
                {
                    var y = post.TopDelta + j;

                    if ((uint)y >= (uint)h)
                        continue;

                    var color = palettes.GetRgba(0, px[j], gamma);
                    var dst = (y * w + x) * 4;
                    rgba[dst] = color.X;
                    rgba[dst + 1] = color.Y;
                    rgba[dst + 2] = color.Z;
                    rgba[dst + 3] = 255;
                }
            }
        }

        var texSize = new Vec2u((uint)w, (uint)h);
        var tex = new Texture(graphics.Graphics2D, texSize)
        {
            MinFilter = TextureFilter.Nearest,
            MagFilter = TextureFilter.Nearest,
        };
        tex.UploadRegion(Vec2u.Zero, texSize, rgba);
        return new(tex, patch.Size, patch.Offset);
    }

    private readonly record struct CachedPatch(Texture Texture, Vec2i Size, Vec2i Offset);
}

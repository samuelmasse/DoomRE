namespace DoomRE;

/// <summary>Draws authentic DOOM <c>STCFN</c> bitmap text strings onto <see cref="AppFrameBuffer"/>.</summary>
[App]
public class AppDoomText(AppPatchCache patches, AppFrameBuffer frameBuffer)
{
    private const int SpaceWidth = 4;
    private const int DefaultLineHeight = 8;

    /// <summary>Measures pixel width of single-line string <paramref name="text"/> in DOOM's HUD font.</summary>
    public int MeasureWidth(ReadOnlySpan<char> text)
    {
        var width = 0;

        foreach (var ch in text)
        {
            if (ch == ' ')
            {
                width += SpaceWidth;
                continue;
            }

            var glyph = patches.GetFontGlyph(ch);
            width += glyph != null ? glyph.Width : SpaceWidth;
        }

        return width;
    }

    /// <summary>Draws single-line <paramref name="text"/> at (<paramref name="x"/>, <paramref name="y"/>).</summary>
    public void DrawText(int x, int y, ReadOnlySpan<char> text)
    {
        var cx = x;

        foreach (var ch in text)
        {
            if (ch == '\n')
                break;

            if (ch == ' ')
            {
                cx += SpaceWidth;
                continue;
            }

            var glyph = patches.GetFontGlyph(ch);

            if (glyph == null)
            {
                cx += SpaceWidth;
                continue;
            }

            if (cx + glyph.Width > AppFrameBuffer.DefaultWidth)
                break;

            frameBuffer.DrawPatch(glyph, (cx, y));
            cx += glyph.Width;
        }
    }

    /// <summary>Draws horizontally centered single-line <paramref name="text"/> at <paramref name="y"/>.</summary>
    public void DrawCenteredText(int y, ReadOnlySpan<char> text)
    {
        var x = (AppFrameBuffer.DefaultWidth - MeasureWidth(text)) / 2;
        DrawText(Math.Max(0, x), y, text);
    }

    /// <summary>Draws multiline <paramref name="text"/> up to <paramref name="maxChars"/> characters.</summary>
    public void DrawMultilineText(int x, int y, ReadOnlySpan<char> text, int maxChars, int lineHeight)
    {
        var cx = x;
        var cy = y;
        var limit = Math.Min(text.Length, maxChars);
        var stepY = lineHeight > 0 ? lineHeight : DefaultLineHeight;

        for (var i = 0; i < limit; i++)
        {
            var ch = text[i];

            if (ch == '\n')
            {
                cx = x;
                cy += stepY;
                continue;
            }

            if (ch == ' ')
            {
                cx += SpaceWidth;
                continue;
            }

            var glyph = patches.GetFontGlyph(ch);

            if (glyph == null)
            {
                cx += SpaceWidth;
                continue;
            }

            if (cx + glyph.Width <= AppFrameBuffer.DefaultWidth)
                frameBuffer.DrawPatch(glyph, (cx, cy));

            cx += glyph.Width;
        }
    }
}

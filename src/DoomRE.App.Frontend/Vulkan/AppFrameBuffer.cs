namespace DoomRE;

/// <summary>CPU-side 8-bit palette-indexed screen buffer shared by BSP rendering, HUD, automap, menus, and wipes.</summary>
[App]
public class AppFrameBuffer
{
    public const int DefaultWidth = 320;
    public const int DefaultHeight = 200;

    private byte[] pixels = new byte[DefaultWidth * DefaultHeight];
    private Vec2i size = (DefaultWidth, DefaultHeight);

    /// <summary>Gets the framebuffer dimensions in pixels.</summary>
    public Vec2i Size => size;
    /// <summary>Gets the framebuffer width in pixels.</summary>
    public int Width => size.X;
    /// <summary>Gets the framebuffer height in pixels.</summary>
    public int Height => size.Y;
    /// <summary>Gets mutable span access to the raw indexed pixel buffer.</summary>
    public Span<byte> Pixels => pixels;

    /// <summary>Resizes the indexed framebuffer when resolution changes.</summary>
    public void Resize(Vec2i newSize)
    {
        if (size == newSize)
            return;

        size = newSize;
        pixels = new byte[newSize.X * newSize.Y];
    }

    /// <summary>Fills the entire framebuffer with <paramref name="colorIndex"/>.</summary>
    public void Clear(byte colorIndex) => pixels.AsSpan().Fill(colorIndex);

    /// <summary>Fills an axis-aligned rectangle clipped to framebuffer bounds.</summary>
    public void FillRect(Vec2i origin, Vec2i rectSize, byte colorIndex)
    {
        var x0 = Math.Max(0, origin.X);
        var y0 = Math.Max(0, origin.Y);
        var x1 = Math.Min(size.X, origin.X + rectSize.X);
        var y1 = Math.Min(size.Y, origin.Y + rectSize.Y);

        if (x0 >= x1 || y0 >= y1)
            return;

        var spanLen = x1 - x0;

        for (var y = y0; y < y1; y++)
            pixels.AsSpan(y * size.X + x0, spanLen).Fill(colorIndex);
    }

    /// <summary>Blits a DOOM column-post patch at logical 320x200 coordinates (<paramref name="pos"/>).</summary>
    public void DrawPatch(WadPatch patch, Vec2i pos) => DrawPatchCore(patch, pos, false);

    /// <summary>Blits a horizontally mirrored DOOM column-post patch (<c>V_DrawPatchFlipped</c>).</summary>
    public void DrawPatchFlipped(WadPatch patch, Vec2i pos) => DrawPatchCore(patch, pos, true);

    private void DrawPatchCore(WadPatch patch, Vec2i pos, bool flipped)
    {
        var baseX = pos.X - patch.Offset.X;
        var baseY = pos.Y - patch.Offset.Y;
        var w = patch.Width;

        for (var col = 0; col < w; col++)
        {
            var dx = baseX + col;

            if ((uint)dx >= (uint)size.X)
                continue;

            var srcCol = flipped ? w - 1 - col : col;

            foreach (var post in patch.GetColumn(srcCol))
            {
                var src = post.Pixels;

                for (var i = 0; i < src.Length; i++)
                {
                    var dy = baseY + post.TopDelta + i;

                    if ((uint)dy < (uint)size.Y)
                        pixels[dy * size.X + dx] = src[i];
                }
            }
        }
    }

    /// <summary>Blits a raw 320x200 flat-tile background across the screen (used for finales and border fills).</summary>
    public void TileFlat(WadFlat flat, Vec2i origin, Vec2i rectSize)
    {
        var src = flat.Pixels;
        var x0 = Math.Max(0, origin.X);
        var y0 = Math.Max(0, origin.Y);
        var x1 = Math.Min(size.X, origin.X + rectSize.X);
        var y1 = Math.Min(size.Y, origin.Y + rectSize.Y);

        for (var y = y0; y < y1; y++)
        {
            var flatRow = (y & 63) << 6;
            var dstRow = y * size.X;

            for (var x = x0; x < x1; x++)
                pixels[dstRow + x] = src[flatRow | (x & 63)];
        }
    }

    /// <summary>Draws a clipped Bresenham line for the vector automap.</summary>
    public void DrawLine(Vec2i p0, Vec2i p1, byte colorIndex, int maxY)
    {
        var x0 = p0.X;
        var y0 = p0.Y;
        var x1 = p1.X;
        var y1 = p1.Y;
        var dx = Math.Abs(x1 - x0);
        var sx = x0 < x1 ? 1 : -1;
        var dy = -Math.Abs(y1 - y0);
        var sy = y0 < y1 ? 1 : -1;
        var err = dx + dy;

        while (true)
        {
            if ((uint)x0 < (uint)size.X && (uint)y0 < (uint)maxY)
                pixels[y0 * size.X + x0] = colorIndex;

            if (x0 == x1 && y0 == y1)
                break;

            var e2 = err * 2;

            if (e2 >= dy)
            {
                err += dy;
                x0 += sx;
            }

            if (e2 <= dx)
            {
                err += dx;
                y0 += sy;
            }
        }
    }
}

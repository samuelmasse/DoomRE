namespace DoomRE;

/// <summary>Low-level column, fuzz, translated, masked, and flat-span software pixel drawers (<c>r_draw.c</c>).</summary>
[Level]
public class BspPixelDrawers(AppWadContent wadContent, AppFrameBuffer frameBuffer, BspViewContext view)
{
    private static readonly int[] FuzzOffsets =
    [
        1, -1, 1, -1, 1, 1, -1, 1, 1, -1,
        1, 1, 1, -1, 1, 1, 1, -1, -1, -1,
        -1, 1, -1, -1, 1, 1, 1, 1, -1, 1,
        -1, 1, 1, -1, -1, 1, 1, -1, -1, -1,
        -1, 1, 1, 1, 1, -1, 1, 1, -1, 1,
    ];

    private int fuzzPos;

    /// <summary>Draws one opaque lit vertical wall column with clean wrapping for any texture height.</summary>
    public void DrawColumn(
        int x,
        int yl,
        int yh,
        int textureMid,
        int fracStep,
        ReadOnlySpan<byte> columnPixels,
        int colormapIndex)
    {
        var count = yh - yl;

        if (count < 0)
            return;

        var dst = frameBuffer.Pixels;
        var stride = frameBuffer.Width;
        var cmap = wadContent.Colormap.GetMap(colormapIndex);
        var texH = columnPixels.Length;
        var frac = textureMid + (yl - view.CenterY) * fracStep;
        var destIdx = (view.Camera.ViewOrigin.Y + yl) * stride + view.Camera.ViewOrigin.X + x;

        if (texH == 128)
        {
            for (var i = 0; i <= count; i++, destIdx += stride, frac += fracStep)
                dst[destIdx] = cmap[columnPixels[(frac >> Fixed16.FracBits) & 127]];

            return;
        }

        if (BitOperations.IsPow2(texH))
        {
            var mask = texH - 1;

            for (var i = 0; i <= count; i++, destIdx += stride, frac += fracStep)
                dst[destIdx] = cmap[columnPixels[(frac >> Fixed16.FracBits) & mask]];

            return;
        }

        for (var i = 0; i <= count; i++, destIdx += stride, frac += fracStep)
        {
            var row = (frac >> Fixed16.FracBits) % texH;

            if (row < 0)
                row += texH;

            dst[destIdx] = cmap[columnPixels[row]];
        }
    }

    /// <summary>Draws one Spectre/partial-invisibility fuzzy refraction column (<c>R_DrawFuzzColumn</c>).</summary>
    public void DrawFuzzColumn(int x, int yl, int yh)
    {
        var clampedYl = Math.Max(1, yl);
        var clampedYh = Math.Min(view.Camera.ViewSize.Y - 2, yh);

        if (clampedYh < clampedYl)
            return;

        var dst = frameBuffer.Pixels;
        var stride = frameBuffer.Width;
        var cmap = wadContent.Colormap.GetMap(6);
        var destIdx = (view.Camera.ViewOrigin.Y + clampedYl) * stride + view.Camera.ViewOrigin.X + x;

        for (var y = clampedYl; y <= clampedYh; y++, destIdx += stride)
        {
            var sampleIdx = destIdx + FuzzOffsets[fuzzPos] * stride;
            dst[destIdx] = cmap[dst[sampleIdx]];

            if (++fuzzPos == FuzzOffsets.Length)
                fuzzPos = 0;
        }
    }

    /// <summary>Draws one vertical column through a multiplayer color-translation LUT plus light colormap.</summary>
    public void DrawTranslatedColumn(
        int x,
        int yl,
        int yh,
        int textureMid,
        int fracStep,
        ReadOnlySpan<byte> columnPixels,
        int colormapIndex,
        int playerColorSlot)
    {
        var count = yh - yl;

        if (count < 0)
            return;

        var dst = frameBuffer.Pixels;
        var stride = frameBuffer.Width;
        var cmap = wadContent.Colormap.GetMap(colormapIndex);
        var trans = wadContent.Colormap.GetPlayerTranslation(playerColorSlot);
        var texH = columnPixels.Length;
        var frac = textureMid + (yl - view.CenterY) * fracStep;
        var destIdx = (view.Camera.ViewOrigin.Y + yl) * stride + view.Camera.ViewOrigin.X + x;

        for (var i = 0; i <= count; i++, destIdx += stride, frac += fracStep)
        {
            var row = Math.Clamp(frac >> Fixed16.FracBits, 0, texH - 1);
            dst[destIdx] = cmap[trans[columnPixels[row]]];
        }
    }

    /// <summary>Draws a clipped vertical masked post (for sprites, psprites, and transparent midtextures).</summary>
    public void DrawMaskedPost(
        int x,
        int topScreen,
        int scale,
        int fracStep,
        WadPatchPost post,
        int clipTop,
        int clipBottom,
        int textureMid,
        int colormapIndex,
        DoomMobjFlags flags)
    {
        var postTop = topScreen + scale * post.TopDelta;
        var postBot = postTop + scale * post.Pixels.Length;
        var yl = (postTop + Fixed16.FracUnit - 1) >> Fixed16.FracBits;
        var yh = (postBot - 1) >> Fixed16.FracBits;

        if (yh >= clipBottom)
            yh = clipBottom - 1;

        if (yl <= clipTop)
            yl = clipTop + 1;

        if (yl > yh)
            return;

        if ((flags & DoomMobjFlags.Shadow) != 0)
        {
            DrawFuzzColumn(x, yl, yh);
            return;
        }

        var postTexMid = textureMid - Fixed16.FromInt(post.TopDelta);
        var transSlot = (int)(((uint)(flags & DoomMobjFlags.TranslationMask)) >> 26);

        if (transSlot != 0)
            DrawTranslatedColumn(x, yl, yh, postTexMid, fracStep, post.Pixels, colormapIndex, transSlot);
        else DrawClampedColumn(x, yl, yh, postTexMid, fracStep, post.Pixels, colormapIndex);
    }

    /// <summary>Draws one horizontal 64x64 flat span (<c>R_DrawSpan</c>).</summary>
    public void DrawSpan(
        int y,
        int x1,
        int x2,
        Vec2i startFrac,
        Vec2i stepFrac,
        ReadOnlySpan<byte> flatPixels,
        int colormapIndex)
    {
        var count = x2 - x1;

        if (count < 0)
            return;

        var dst = frameBuffer.Pixels;
        var cmap = wadContent.Colormap.GetMap(colormapIndex);
        var destIdx = (view.Camera.ViewOrigin.Y + y) * frameBuffer.Width + view.Camera.ViewOrigin.X + x1;
        var xf = startFrac.X;
        var yf = startFrac.Y;

        for (var i = 0; i <= count; i++, destIdx++)
        {
            var spot = ((yf >> 10) & (63 * 64)) + ((xf >> 16) & 63);
            dst[destIdx] = cmap[flatPixels[spot]];
            xf += stepFrac.X;
            yf += stepFrac.Y;
        }
    }

    private void DrawClampedColumn(
        int x,
        int yl,
        int yh,
        int textureMid,
        int fracStep,
        ReadOnlySpan<byte> postPixels,
        int colormapIndex)
    {
        var dst = frameBuffer.Pixels;
        var stride = frameBuffer.Width;
        var cmap = wadContent.Colormap.GetMap(colormapIndex);
        var maxRow = postPixels.Length - 1;
        var frac = textureMid + (yl - view.CenterY) * fracStep;
        var destIdx = (view.Camera.ViewOrigin.Y + yl) * stride + view.Camera.ViewOrigin.X + x;

        for (var y = yl; y <= yh; y++, destIdx += stride, frac += fracStep)
        {
            var row = Math.Clamp(frac >> Fixed16.FracBits, 0, maxRow);
            dst[destIdx] = cmap[postPixels[row]];
        }
    }
}

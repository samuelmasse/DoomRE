namespace DoomRE;

/// <summary>Limit-removed visplane accumulation, sky rendering, and horizontal span conversion (<c>r_plane.c</c>).</summary>
[Level]
public class BspPlanePass(AppWadContent wadContent, LevelMap map, BspViewContext view, BspPixelDrawers drawers)
{
    private const int AngleToSkyShift = 22;
    private const int SkyTextureMid = 100 * Fixed16.FracUnit;

    private readonly List<BspVisplane> pool = [];
    private PlaneScratch scratch;
    private int activeCount;

    /// <summary>Gets the number of active visplanes accumulated in the last frame.</summary>
    public int ActivePlaneCount => activeCount;
    /// <summary>Gets the pooled visplane capacity allocated so far.</summary>
    public int PoolCount => pool.Count;

    /// <summary>Resizes per-row span caches for a new viewport height.</summary>
    public void Resize(int viewHeight)
    {
        pool.Clear();
        activeCount = 0;
        scratch = new()
        {
            SpanStart = new int[viewHeight],
            CachedHeight = new int[viewHeight],
            CachedDistance = new int[viewHeight],
            CachedXStep = new int[viewHeight],
            CachedYStep = new int[viewHeight],
        };
    }

    /// <summary>Resets active visplanes and horizontal texture-stepping vectors at frame start.</summary>
    public void Clear()
    {
        activeCount = 0;
        scratch.CachedHeight.AsSpan().Clear();
        var angle = (int)((view.Camera.Angle - BamAngle.Ang90) >> BamAngle.AngleToFineShift);
        scratch.BaseXScale = Fixed16.Div(DoomTables.FineCos(angle), view.CenterXFrac);
        scratch.BaseYScale = -Fixed16.Div(DoomTables.FineSin(angle), view.CenterXFrac);
    }

    /// <summary>Finds or allocates a visplane matching height, flat index, and light level.</summary>
    public BspVisplane FindPlane(int height, int picNum, int lightLevel)
    {
        if (picNum == map.SkyFlatIndex)
        {
            height = 0;
            lightLevel = 0;
        }

        for (var i = 0; i < activeCount; i++)
        {
            var existing = pool[i];

            if (existing.Height == height && existing.PicNum == picNum && existing.LightLevel == lightLevel)
                return existing;
        }

        return AllocatePlane(height, picNum, lightLevel);
    }

    /// <summary>Ensures <paramref name="plane"/> has no overlapping columns in the given span.</summary>
    public BspVisplane CheckPlane(BspVisplane plane, int start, int stop)
    {
        var intrL = Math.Max(start, plane.MinX);
        var unionL = Math.Min(start, plane.MinX);
        var intrH = Math.Min(stop, plane.MaxX);
        var unionH = Math.Max(stop, plane.MaxX);
        var x = intrL;

        while (x <= intrH && plane.Top[x + 1] == BspVisplane.Unused)
            x++;

        if (x > intrH)
        {
            plane.MinX = unionL;
            plane.MaxX = unionH;
            return plane;
        }

        var split = AllocatePlane(plane.Height, plane.PicNum, plane.LightLevel);
        split.MinX = start;
        split.MaxX = stop;
        return split;
    }

    /// <summary>Renders all accumulated sky and flat visplanes for the current frame.</summary>
    public void DrawPlanes()
    {
        for (var i = 0; i < activeCount; i++)
        {
            var pl = pool[i];

            if (pl.MinX > pl.MaxX)
                continue;

            if (pl.PicNum == map.SkyFlatIndex)
                DrawSkyPlane(pl);
            else DrawFlatPlane(pl);
        }
    }

    private BspVisplane AllocatePlane(int height, int picNum, int lightLevel)
    {
        BspVisplane pl;

        if (activeCount < pool.Count)
            pl = pool[activeCount];
        else
        {
            pl = new(view.Camera.ViewSize.X);
            pool.Add(pl);
        }

        activeCount++;
        pl.Reset(height, picNum, lightLevel, view.Camera.ViewSize.X);
        return pl;
    }

    private void DrawSkyPlane(BspVisplane pl)
    {
        var skyTex = wadContent.Textures.GetTexture(map.SkyTextureIndex);
        var iscale = view.PspriteIScale;

        for (var x = pl.MinX; x <= pl.MaxX; x++)
        {
            var top = pl.Top[x + 1];

            if (top == BspVisplane.Unused)
                continue;

            var bottom = pl.Bottom[x + 1];

            if (top > bottom)
                continue;

            var col = (int)((view.Camera.Angle + view.XToViewAngle[x]) >> AngleToSkyShift);
            // Sky always uses colormap 0 (un-inverted even under invulnerability).
            drawers.DrawColumn(x, top, bottom, SkyTextureMid, iscale, skyTex.GetColumnPixels(col), 0);
        }
    }

    private void DrawFlatPlane(BspVisplane pl)
    {
        var flatIdx = map.FlatTranslation[pl.PicNum];
        var flatPixels = wadContent.Textures.GetFlat(flatIdx).Pixels;
        var planeHeight = Math.Abs(pl.Height - view.Camera.Position.Z);
        var lightBand = (pl.LightLevel >> BspViewContext.LightSegShift) + view.Camera.ExtraLight;
        var stop = pl.MaxX + 1;
        pl.Top[stop + 1] = BspVisplane.Unused;
        pl.Top[pl.MinX] = BspVisplane.Unused;

        for (var x = pl.MinX; x <= stop; x++)
            MakeSpans(x, pl.Top[x], pl.Bottom[x], pl.Top[x + 1], pl.Bottom[x + 1], planeHeight, lightBand, flatPixels);
    }

    private void MakeSpans(
        int x,
        int t1,
        int b1,
        int t2,
        int b2,
        int planeHeight,
        int lightBand,
        ReadOnlySpan<byte> flatPixels)
    {
        while (t1 < t2 && t1 <= b1)
        {
            MapPlane(t1, scratch.SpanStart[t1], x - 1, planeHeight, lightBand, flatPixels);
            t1++;
        }

        while (b1 > b2 && b1 >= t1)
        {
            MapPlane(b1, scratch.SpanStart[b1], x - 1, planeHeight, lightBand, flatPixels);
            b1--;
        }

        while (t2 < t1 && t2 <= b2)
        {
            scratch.SpanStart[t2] = x;
            t2++;
        }

        while (b2 > b1 && b2 >= t2)
        {
            scratch.SpanStart[b2] = x;
            b2--;
        }
    }

    private void MapPlane(
        int y,
        int x1,
        int x2,
        int planeHeight,
        int lightBand,
        ReadOnlySpan<byte> flatPixels)
    {
        if (x2 < x1 || (uint)y >= (uint)view.Camera.ViewSize.Y)
            return;

        int distance;
        int xStep;
        int yStep;

        if (planeHeight != scratch.CachedHeight[y])
        {
            scratch.CachedHeight[y] = planeHeight;
            distance = scratch.CachedDistance[y] = Fixed16.Mul(planeHeight, view.YSlope[y]);
            xStep = scratch.CachedXStep[y] = Fixed16.Mul(distance, scratch.BaseXScale);
            yStep = scratch.CachedYStep[y] = Fixed16.Mul(distance, scratch.BaseYScale);
        }
        else
        {
            distance = scratch.CachedDistance[y];
            xStep = scratch.CachedXStep[y];
            yStep = scratch.CachedYStep[y];
        }

        var length = Fixed16.Mul(distance, view.DistScale[x1]);
        var angle = (int)((view.Camera.Angle + view.XToViewAngle[x1]) >> BamAngle.AngleToFineShift);
        var xFrac = view.Camera.Position.X + Fixed16.Mul(DoomTables.FineCos(angle), length);
        var yFrac = -view.Camera.Position.Y - Fixed16.Mul(DoomTables.FineSin(angle), length);
        var cmap = view.GetZColormap(lightBand, distance);
        drawers.DrawSpan(y, x1, x2, (xFrac, yFrac), (xStep, yStep), flatPixels, cmap);
    }

    private struct PlaneScratch
    {
        public int[] SpanStart;
        public int[] CachedHeight;
        public int[] CachedDistance;
        public int[] CachedXStep;
        public int[] CachedYStep;
        public int BaseXScale;
        public int BaseYScale;
    }
}

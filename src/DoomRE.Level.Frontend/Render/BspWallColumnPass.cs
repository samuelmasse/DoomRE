namespace DoomRE;

/// <summary>Draws clipped wall columns, records drawsegs, and renders masked midtextures (<c>r_segs.c</c>).</summary>
[Level]
public class BspWallColumnPass(
    AppWadContent wadContent,
    LevelMap map,
    BspViewContext view,
    BspPixelDrawers drawers,
    BspPlanePass planes,
    BspWallTierSetup tierSetup)
{
    private const int HeightBits = 12;
    private const int HeightUnit = 1 << HeightBits;

    private readonly List<BspDrawSeg> drawSegs = [];
    private readonly List<short> openings = [];
    private short[] floorClip = [];
    private short[] ceilingClip = [];
    private short[] negOneArray = [];
    private short[] screenHeightArray = [];

    /// <summary>Gets recorded visible drawsegs for the current frame.</summary>
    public List<BspDrawSeg> DrawSegs => drawSegs;
    /// <summary>Gets the shared openings clip-array storage referenced by drawseg offsets.</summary>
    public List<short> Openings => openings;
    /// <summary>Gets the full-screen bottom clip array.</summary>
    public short[] ScreenHeightArray => screenHeightArray;
    /// <summary>Gets the full-screen top clip array (-1).</summary>
    public short[] NegOneArray => negOneArray;

    /// <summary>Resizes per-column clip buffers for viewport dimensions.</summary>
    public void Resize(Vec2i viewSize)
    {
        floorClip = new short[viewSize.X];
        ceilingClip = new short[viewSize.X];
        negOneArray = new short[viewSize.X];
        screenHeightArray = new short[viewSize.X];
        negOneArray.AsSpan().Fill(-1);
        screenHeightArray.AsSpan().Fill((short)viewSize.Y);
    }

    /// <summary>Clears drawsegs, openings, and vertical clip arrays at frame start.</summary>
    public void Clear()
    {
        var h = (short)view.Camera.ViewSize.Y;
        drawSegs.Clear();
        openings.Clear();
        floorClip.AsSpan().Fill(h);
        ceilingClip.AsSpan().Fill(-1);
    }

    /// <summary>Reads the recorded top sprite/masked clip bound at column <paramref name="x"/>.</summary>
    public short ReadTopClip(in BspDrawSeg ds, int x) => ds.Clips.TopClipOffset switch
    {
        -1 => negOneArray[x],
        -2 => screenHeightArray[x],
        -3 => negOneArray[x],
        var off => openings[off + (x - ds.X1)],
    };

    /// <summary>Reads the recorded bottom sprite/masked clip bound at column <paramref name="x"/>.</summary>
    public short ReadBottomClip(in BspDrawSeg ds, int x) => ds.Clips.BottomClipOffset switch
    {
        -1 => screenHeightArray[x],
        -2 => screenHeightArray[x],
        -3 => negOneArray[x],
        var off => openings[off + (x - ds.X1)],
    };

    /// <summary>Draws a visible subsector wall span [<paramref name="start"/>..<paramref name="stop"/>] and records its drawseg.</summary>
    public void StoreWallRange(
        int segIndex,
        uint rwAngle1,
        LevelSector frontSector,
        LevelSector? backSector,
        ref BspVisplane? floorPlane,
        ref BspVisplane? ceilingPlane,
        int start,
        int stop)
    {
        if (start > stop)
            return;

        ref readonly var seg = ref map.Segs[segIndex];
        ref var line = ref map.Linedefs[seg.Linedef];
        ref readonly var side = ref map.Sidedefs[seg.Sidedef];
        line.Flags |= DoomLineFlags.Mapped;

        var geom = tierSetup.ComputeGeometry(seg, side, rwAngle1, start, stop);
        var wall = tierSetup.Prepare(line, side, frontSector, backSector, start, stop, openings, out var ds);
        ds.SegIndex = segIndex;
        ds.X1 = start;
        ds.X2 = stop;
        ds.Scale1 = geom.Scale1;
        ds.Scale2 = geom.Scale2;
        ds.ScaleStep = geom.ScaleStep;

        if (wall.MarkCeiling && ceilingPlane != null)
            ceilingPlane = planes.CheckPlane(ceilingPlane, start, stop);

        if (wall.MarkFloor && floorPlane != null)
            floorPlane = planes.CheckPlane(floorPlane, start, stop);

        var lightBand = tierSetup.ComputeLightBand(frontSector, seg);
        RenderSegLoop(start, stop, geom, lightBand, in wall, floorPlane, ceilingPlane, in ds);
        SaveSpriteClips(start, stop, wall.HasMasked, ref ds);
        drawSegs.Add(ds);
    }

    /// <summary>Draws a masked midtexture range clipped against its drawseg's saved bounds (<c>R_RenderMaskedSegRange</c>).</summary>
    public void RenderMaskedSegRange(in BspDrawSeg ds, int x1, int x2)
    {
        if (ds.Clips.MaskedColOffset < 0)
            return;

        ref readonly var seg = ref map.Segs[ds.SegIndex];
        ref readonly var side = ref map.Sidedefs[seg.Sidedef];
        ref readonly var line = ref map.Linedefs[seg.Linedef];
        var texIdx = map.TextureTranslation[side.MidTexture];

        if (texIdx <= 0)
            return;

        var tex = wadContent.Textures.GetTexture(texIdx);
        var front = map.Sectors[seg.FrontSector];
        var back = map.Sectors[seg.BackSector];
        var lightBand = tierSetup.ComputeLightBand(front, seg);
        var texMid = ((line.Flags & DoomLineFlags.DontPegBottom) != 0
            ? Math.Max(front.Metrics.FloorHeight, back.Metrics.FloorHeight) + Fixed16.FromInt(tex.Height) - view.Camera.Position.Z
            : Math.Min(front.Metrics.CeilingHeight, back.Metrics.CeilingHeight) - view.Camera.Position.Z) + side.TextureOffset.Y;
        var scale = ds.Scale1 + (x1 - ds.X1) * ds.ScaleStep;

        for (var x = x1; x <= x2; x++, scale += ds.ScaleStep)
        {
            var colIdx = openings[ds.Clips.MaskedColOffset + (x - ds.X1)];

            if (colIdx == short.MaxValue)
                continue;

            var topClip = ReadTopClip(in ds, x);
            var botClip = ReadBottomClip(in ds, x);
            var cmap = view.GetScaleColormap(lightBand, scale);
            var topScreen = view.CenterYFrac - Fixed16.Mul(texMid, scale);
            var iscale = (int)(0xFFFFFFFFu / (uint)Math.Max(1, scale));

            foreach (var post in tex.GetMaskedColumn(colIdx))
                drawers.DrawMaskedPost(x, topScreen, scale, iscale, post, topClip, botClip, texMid, cmap, DoomMobjFlags.None);

            openings[ds.Clips.MaskedColOffset + (x - ds.X1)] = short.MaxValue;
        }
    }

    private void RenderSegLoop(
        int start,
        int stop,
        BspWallGeometry geom,
        int lightBand,
        in BspWallTiers wall,
        BspVisplane? floorPlane,
        BspVisplane? ceilingPlane,
        in BspDrawSeg ds)
    {
        var scale = geom.Scale1;
        var cy4 = view.CenterYFrac >> 4;
        var topFrac = cy4 - Fixed16.Mul(wall.Heights.WorldTop >> 4, scale);
        var topStep = -Fixed16.Mul(geom.ScaleStep, wall.Heights.WorldTop >> 4);
        var botFrac = cy4 - Fixed16.Mul(wall.Heights.WorldBottom >> 4, scale);
        var botStep = -Fixed16.Mul(geom.ScaleStep, wall.Heights.WorldBottom >> 4);
        var pixHigh = cy4 - Fixed16.Mul(wall.Heights.WorldHigh >> 4, scale);
        var pixHighStep = -Fixed16.Mul(geom.ScaleStep, wall.Heights.WorldHigh >> 4);
        var pixLow = cy4 - Fixed16.Mul(wall.Heights.WorldLow >> 4, scale);
        var pixLowStep = -Fixed16.Mul(geom.ScaleStep, wall.Heights.WorldLow >> 4);
        var segTextured = wall.Mid.Tex != 0 || wall.Top.Tex != 0 || wall.Bottom.Tex != 0 || wall.HasMasked;

        for (var x = start; x <= stop; x++)
        {
            var yl = Math.Max((topFrac + HeightUnit - 1) >> HeightBits, ceilingClip[x] + 1);
            var yh = Math.Min(botFrac >> HeightBits, floorClip[x] - 1);
            MarkVisplaneSpans(x, yl, yh, in wall, floorPlane, ceilingPlane);

            var texCol = 0;
            var cmap = 0;
            var iscale = 0;

            if (segTextured)
            {
                var angle = (int)((geom.CenterAngle + view.XToViewAngle[x]) >> BamAngle.AngleToFineShift);
                texCol = (geom.Offset - Fixed16.Mul(DoomTables.FineTan(angle & 4095), geom.Distance)) >> Fixed16.FracBits;
                cmap = view.GetScaleColormap(lightBand, scale);
                iscale = (int)(0xFFFFFFFFu / (uint)Math.Max(1, scale));
            }

            DrawColumnTiers(x, yl, yh, texCol, cmap, iscale, ref pixHigh, pixHighStep, ref pixLow, pixLowStep, in wall, in ds);
            scale += geom.ScaleStep;
            topFrac += topStep;
            botFrac += botStep;
        }
    }

    private void MarkVisplaneSpans(int x, int yl, int yh, in BspWallTiers wall, BspVisplane? floorPlane, BspVisplane? ceilingPlane)
    {
        if (wall.MarkCeiling && ceilingPlane != null)
        {
            var cTop = ceilingClip[x] + 1;
            var cBot = Math.Min(yl - 1, floorClip[x] - 1);

            if (cTop <= cBot)
            {
                ceilingPlane.Top[x + 1] = (ushort)cTop;
                ceilingPlane.Bottom[x + 1] = (ushort)cBot;
            }
        }

        if (wall.MarkFloor && floorPlane != null)
        {
            var fTop = Math.Max(yh + 1, ceilingClip[x] + 1);
            var fBot = floorClip[x] - 1;

            if (fTop <= fBot)
            {
                floorPlane.Top[x + 1] = (ushort)fTop;
                floorPlane.Bottom[x + 1] = (ushort)fBot;
            }
        }
    }

    private void DrawColumnTiers(
        int x,
        int yl,
        int yh,
        int texCol,
        int cmap,
        int iscale,
        ref int pixHigh,
        int pixHighStep,
        ref int pixLow,
        int pixLowStep,
        in BspWallTiers wall,
        in BspDrawSeg ds)
    {
        if (wall.Mid.Tex != 0)
        {
            var tex = wadContent.Textures.GetTexture(wall.Mid.Tex);
            drawers.DrawColumn(x, yl, yh, wall.Mid.TexMid, iscale, tex.GetColumnPixels(texCol), cmap);
            ceilingClip[x] = (short)view.Camera.ViewSize.Y;
            floorClip[x] = -1;
            return;
        }

        DrawUpperAndLowerTiers(x, yl, yh, texCol, cmap, iscale, ref pixHigh, pixHighStep, ref pixLow, pixLowStep, in wall);

        if (wall.HasMasked)
            openings[ds.Clips.MaskedColOffset + (x - ds.X1)] = (short)texCol;
    }

    private void DrawUpperAndLowerTiers(
        int x,
        int yl,
        int yh,
        int texCol,
        int cmap,
        int iscale,
        ref int pixHigh,
        int pixHighStep,
        ref int pixLow,
        int pixLowStep,
        in BspWallTiers wall)
    {
        if (wall.Top.Tex != 0)
        {
            var mid = Math.Min(pixHigh >> HeightBits, floorClip[x] - 1);
            pixHigh += pixHighStep;

            if (mid >= yl)
            {
                var tex = wadContent.Textures.GetTexture(wall.Top.Tex);
                drawers.DrawColumn(x, yl, mid, wall.Top.TexMid, iscale, tex.GetColumnPixels(texCol), cmap);
                ceilingClip[x] = (short)mid;
            }
            else ceilingClip[x] = (short)(yl - 1);
        }
        else if (wall.MarkCeiling)
            ceilingClip[x] = (short)(yl - 1);

        if (wall.Bottom.Tex != 0)
        {
            var mid = Math.Max((pixLow + HeightUnit - 1) >> HeightBits, ceilingClip[x] + 1);
            pixLow += pixLowStep;

            if (mid <= yh)
            {
                var tex = wadContent.Textures.GetTexture(wall.Bottom.Tex);
                drawers.DrawColumn(x, mid, yh, wall.Bottom.TexMid, iscale, tex.GetColumnPixels(texCol), cmap);
                floorClip[x] = (short)mid;
            }
            else floorClip[x] = (short)(yh + 1);
        }
        else if (wall.MarkFloor)
            floorClip[x] = (short)(yh + 1);
    }

    private void SaveSpriteClips(int start, int stop, bool hasMasked, ref BspDrawSeg ds)
    {
        if (((ds.Clips.Silhouette & BspDrawSeg.SilTop) != 0 || hasMasked) && ds.Clips.TopClipOffset == -1)
        {
            ds.Clips.TopClipOffset = openings.Count;

            for (var x = start; x <= stop; x++)
                openings.Add(ceilingClip[x]);
        }

        if (((ds.Clips.Silhouette & BspDrawSeg.SilBottom) != 0 || hasMasked) && ds.Clips.BottomClipOffset == -1)
        {
            ds.Clips.BottomClipOffset = openings.Count;

            for (var x = start; x <= stop; x++)
                openings.Add(floorClip[x]);
        }

        if (hasMasked && (ds.Clips.Silhouette & BspDrawSeg.SilTop) == 0)
        {
            ds.Clips.Silhouette |= BspDrawSeg.SilTop;
            ds.Clips.TopSilHeight = int.MinValue;
        }

        if (hasMasked && (ds.Clips.Silhouette & BspDrawSeg.SilBottom) == 0)
        {
            ds.Clips.Silhouette |= BspDrawSeg.SilBottom;
            ds.Clips.BottomSilHeight = int.MaxValue;
        }
    }
}

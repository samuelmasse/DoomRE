namespace DoomRE;

/// <summary>Limit-removed sprite projection, back-to-front sorting, drawseg clipping, and weapon psprites (<c>r_things.c</c>).</summary>
[Level]
public class BspSpritePass(
    AppWadContent wadContent,
    LevelMap map,
    LevelThinkerOrder thinkers,
    BspViewContext view,
    BspPixelDrawers drawers,
    BspSegPass segs)
{
    private const int MinZ = Fixed16.FracUnit * 4;
    private const int BaseYCenter = 100;

    private readonly List<BspVisSprite> visSprites = [];
    private short[] clipTop = [];
    private short[] clipBot = [];

    /// <summary>Gets the number of projected sprites collected in the last frame.</summary>
    public int VisibleSpriteCount => visSprites.Count;

    /// <summary>Resizes per-column sprite clipping scratch arrays.</summary>
    public void Resize(int viewWidth)
    {
        clipTop = new short[viewWidth];
        clipBot = new short[viewWidth];
    }

    /// <summary>Clears collected visible sprites for a new frame.</summary>
    public void Clear() => visSprites.Clear();

    /// <summary>Projects all map objects linked into <paramref name="sector"/> once per frame.</summary>
    public void AddSprites(LevelSector sector, int viewerSlot)
    {
        if (sector.Metrics.ValidCount == map.ValidCount)
            return;

        sector.Metrics.ValidCount = map.ValidCount;
        var lightBand = (sector.Metrics.LightLevel >> BspViewContext.LightSegShift) + view.Camera.ExtraLight;

        foreach (var slot in sector.ThingSlots)
        {
            if (slot == viewerSlot || !thinkers.TryGet(slot, out var ent))
                continue;

            ProjectSprite(ent, lightBand);
        }
    }

    /// <summary>Draws all collected sprites and masked midtextures back-to-front, followed by player psprites.</summary>
    public void DrawMasked(WorldPlayerSession player, LevelSector playerSector)
    {
        visSprites.Sort(static (a, b) => a.Span.Scale.CompareTo(b.Span.Scale));

        for (var i = 0; i < visSprites.Count; i++)
            DrawSprite(visSprites[i]);

        for (var i = segs.DrawSegs.Count - 1; i >= 0; i--)
        {
            var ds = segs.DrawSegs[i];

            if (ds.Clips.MaskedColOffset >= 0)
                segs.RenderMaskedSegRange(in ds, ds.X1, ds.X2);
        }

        DrawPlayerSprites(player, playerSector);
    }

    private void ProjectSprite(EntMutIdx ent, int lightBand)
    {
        var pos = ent.Position;
        var trX = pos.X - view.Camera.Position.X;
        var trY = pos.Y - view.Camera.Position.Y;
        var tz = Fixed16.Mul(trX, view.Camera.ViewCos) + Fixed16.Mul(trY, view.Camera.ViewSin);

        if (tz < MinZ)
            return;

        var tx = -Fixed16.Mul(trY, view.Camera.ViewCos) + Fixed16.Mul(trX, view.Camera.ViewSin);

        if (Math.Abs(tx) > (tz << 2))
            return;

        if (!TryResolveSpritePatch(ent.Sprite, ent.Frame, pos, ent.Angle, out var patchIdx, out var flip))
            return;

        var xScale = Fixed16.Div(view.Projection, tz);
        var patch = wadContent.Sprites.GetPatch(patchIdx);

        if (!TryComputeHorizontalSpan(tx - Fixed16.FromInt(patch.Offset.X), patch.Width, xScale, flip, out var xSpan))
            return;

        var topZ = pos.Z + Fixed16.FromInt(patch.Offset.Y);
        var fullBright = (ent.Frame & DoomStateDef.FullBrightFlag) != 0;
        var cmap = view.Camera.FixedColormap != 0
            ? view.Camera.FixedColormap
            : fullBright ? 0 : view.GetScaleColormap(lightBand, xScale);

        visSprites.Add(new()
        {
            Span = new()
            {
                X1 = xSpan.Cx1,
                X2 = xSpan.Cx2,
                Scale = xScale,
                StartFrac = xSpan.StartFrac,
                XIscale = xSpan.XIscale,
                TextureMid = topZ - view.Camera.Position.Z,
                PatchIndex = patchIdx,
                ColormapIndex = cmap,
            },
            WorldPos = pos,
            TopZ = topZ,
            Flags = ent.Flags,
        });
    }

    private bool TryResolveSpritePatch(
        DoomSpriteId sprite,
        int stateFrame,
        Vec3i pos,
        uint angle,
        out int patchIdx,
        out bool flip)
    {
        patchIdx = -1;
        flip = false;
        var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(sprite));
        var frameIdx = stateFrame & DoomStateDef.FrameMask;

        if (def == null || (uint)frameIdx >= (uint)def.FrameCount)
            return false;

        var frame = def.GetFrame(frameIdx);
        var rot = frame.HasRotations
            ? (int)((view.PointToAngle((pos.X, pos.Y)) - angle + (BamAngle.Ang45 / 2u) * 9u) >> 29)
            : 0;
        patchIdx = frame.GetPatch(rot);
        flip = frame.IsFlipped(rot);
        return patchIdx >= 0;
    }

    private bool TryComputeHorizontalSpan(
        int txLeft,
        int patchWidth,
        int xScale,
        bool flip,
        out (int Cx1, int Cx2, int StartFrac, int XIscale) span)
    {
        span = default;
        var viewW = view.Camera.ViewSize.X;
        var x1 = (view.CenterXFrac + Fixed16.Mul(txLeft, xScale)) >> Fixed16.FracBits;

        if (x1 > viewW)
            return false;

        var x2 = ((view.CenterXFrac + Fixed16.Mul(txLeft + Fixed16.FromInt(patchWidth), xScale)) >> Fixed16.FracBits) - 1;

        if (x2 < 0)
            return false;

        var cx1 = Math.Max(0, x1);
        var cx2 = Math.Min(viewW - 1, x2);
        var iscale = Fixed16.Div(Fixed16.FracUnit, xScale);
        var xIscale = flip ? -iscale : iscale;
        var startFrac = flip ? Fixed16.FromInt(patchWidth) - 1 : 0;

        if (cx1 > x1)
            startFrac += xIscale * (cx1 - x1);

        span = (cx1, cx2, startFrac, xIscale);
        return true;
    }

    private void DrawSprite(in BspVisSprite spr)
    {
        var x1 = spr.Span.X1;
        var x2 = spr.Span.X2;
        clipBot.AsSpan(x1, x2 - x1 + 1).Fill(-2);
        clipTop.AsSpan(x1, x2 - x1 + 1).Fill(-2);

        for (var i = segs.DrawSegs.Count - 1; i >= 0; i--)
        {
            var ds = segs.DrawSegs[i];

            if (ds.X1 > x2 || ds.X2 < x1 || (ds.Clips.Silhouette == 0 && ds.Clips.MaskedColOffset < 0))
                continue;

            var r1 = Math.Max(ds.X1, x1);
            var r2 = Math.Min(ds.X2, x2);
            var lowScale = Math.Min(ds.Scale1, ds.Scale2);
            var highScale = Math.Max(ds.Scale1, ds.Scale2);

            if (highScale < spr.Span.Scale
                || (lowScale < spr.Span.Scale && !IsPointBehindSeg(spr.WorldPos, ds.SegIndex)))
            {
                if (ds.Clips.MaskedColOffset >= 0)
                    segs.RenderMaskedSegRange(in ds, r1, r2);

                continue;
            }

            ApplyDrawSegClip(in ds, in spr, r1, r2);
        }

        var viewH = (short)view.Camera.ViewSize.Y;

        for (var x = x1; x <= x2; x++)
        {
            if (clipBot[x] == -2)
                clipBot[x] = viewH;

            if (clipTop[x] == -2)
                clipTop[x] = -1;
        }

        DrawVisSpriteSpan(in spr.Span, spr.Flags, clipTop, clipBot);
    }

    private void ApplyDrawSegClip(in BspDrawSeg ds, in BspVisSprite spr, int r1, int r2)
    {
        var sil = ds.Clips.Silhouette;

        if (spr.WorldPos.Z >= ds.Clips.BottomSilHeight)
            sil &= ~BspDrawSeg.SilBottom;

        if (spr.TopZ <= ds.Clips.TopSilHeight)
            sil &= ~BspDrawSeg.SilTop;

        if ((sil & BspDrawSeg.SilBottom) != 0)
        {
            for (var x = r1; x <= r2; x++)
            {
                if (clipBot[x] == -2)
                    clipBot[x] = segs.ReadBottomClip(in ds, x);
            }
        }

        if ((sil & BspDrawSeg.SilTop) != 0)
        {
            for (var x = r1; x <= r2; x++)
            {
                if (clipTop[x] == -2)
                    clipTop[x] = segs.ReadTopClip(in ds, x);
            }
        }
    }

    private bool IsPointBehindSeg(Vec3i point, int segIndex)
    {
        ref readonly var seg = ref map.Segs[segIndex];
        var v1 = map.Vertexes[seg.V1];
        var v2 = map.Vertexes[seg.V2];
        return Fixed16.PointOnSide((point.X, point.Y), v1, v2 - v1) != 0;
    }

    private void DrawPlayerSprites(WorldPlayerSession player, LevelSector playerSector)
    {
        var lightBand = (playerSector.Metrics.LightLevel >> BspViewContext.LightSegShift) + view.Camera.ExtraLight;
        var invis = player.Powers[(int)DoomPowerType.Invisibility];
        var flags = invis > 4 * 32 || (invis & 8) != 0 ? DoomMobjFlags.Shadow : DoomMobjFlags.None;

        for (var i = 0; i < WorldPlayerSession.PspriteCount; i++)
        {
            var psp = player.Psprites[i];

            if (psp.State != DoomStateId.S_NULL)
                DrawPsprite(psp, lightBand, flags);
        }
    }

    private void DrawPsprite(DoomPspriteState psp, int lightBand, DoomMobjFlags flags)
    {
        var st = DoomInfoCatalog.GetState(psp.State);
        var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(st.Sprite));
        var frameIdx = st.Frame & DoomStateDef.FrameMask;

        if (def == null || (uint)frameIdx >= (uint)def.FrameCount)
            return;

        var frame = def.GetFrame(frameIdx);
        var patchIdx = frame.GetPatch(0);

        if (patchIdx < 0)
            return;

        var patch = wadContent.Sprites.GetPatch(patchIdx);
        var txLeft = psp.Offset.X - Fixed16.FromInt(160) - Fixed16.FromInt(patch.Offset.X);

        if (!TryComputeHorizontalSpan(txLeft, patch.Width, view.PspriteScale, frame.IsFlipped(0), out var xSpan))
            return;

        var fullBright = (st.Frame & DoomStateDef.FullBrightFlag) != 0;
        var cmap = view.Camera.FixedColormap != 0
            ? view.Camera.FixedColormap
            : fullBright ? 0 : view.GetScaleColormap(lightBand, Fixed16.FromInt(64));

        var span = new BspVisSpriteSpan
        {
            X1 = xSpan.Cx1,
            X2 = xSpan.Cx2,
            Scale = view.PspriteScale,
            StartFrac = xSpan.StartFrac,
            XIscale = frame.IsFlipped(0) ? -view.PspriteIScale : view.PspriteIScale,
            TextureMid = Fixed16.FromInt(BaseYCenter) + Fixed16.FracUnit / 2 - (psp.Offset.Y - Fixed16.FromInt(patch.Offset.Y)),
            PatchIndex = patchIdx,
            ColormapIndex = cmap,
        };
        DrawVisSpriteSpan(in span, flags, segs.NegOneArray, segs.ScreenHeightArray);
    }

    private void DrawVisSpriteSpan(in BspVisSpriteSpan span, DoomMobjFlags flags, short[] topClips, short[] botClips)
    {
        var patch = wadContent.Sprites.GetPatch(span.PatchIndex);
        var topScreen = view.CenterYFrac - Fixed16.Mul(span.TextureMid, span.Scale);
        var absIscale = Math.Abs(span.XIscale);
        var frac = span.StartFrac;

        for (var x = span.X1; x <= span.X2; x++, frac += span.XIscale)
        {
            var col = Math.Clamp(frac >> Fixed16.FracBits, 0, patch.Width - 1);

            foreach (var post in patch.GetColumn(col))
                drawers.DrawMaskedPost(x, topScreen, span.Scale, absIscale, post, topClips[x], botClips[x],
                    span.TextureMid, span.ColormapIndex, flags);
        }
    }
}

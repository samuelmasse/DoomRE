namespace DoomRE;

/// <summary>Prepares single- and two-sided wall tiers, silhouette clips, and lighting for <see cref="BspWallColumnPass"/>.</summary>
[Level]
public class BspWallTierSetup(AppWadContent wadContent, LevelMap map, BspViewContext view)
{
    /// <summary>Computes perspective scales, normal distance, and horizontal texture offset for a seg range.</summary>
    public BspWallGeometry ComputeGeometry(in LevelSeg seg, in LevelSidedef side, uint rwAngle1, int start, int stop)
    {
        var rwNormalAngle = seg.Angle + BamAngle.Ang90;
        var diff = rwNormalAngle - rwAngle1;
        var offAngle = diff > BamAngle.Ang180 ? 0u - diff : diff;

        if (offAngle > BamAngle.Ang90)
            offAngle = BamAngle.Ang90;

        var hyp = view.PointToDist(map.Vertexes[seg.V1]);
        var rwDistance = Fixed16.Mul(hyp, DoomTables.FineSin((int)((BamAngle.Ang90 - offAngle) >> BamAngle.AngleToFineShift)));
        var scale1 = view.ScaleFromGlobalAngle(view.Camera.Angle + view.XToViewAngle[start], rwNormalAngle, rwDistance);
        var scale2 = stop > start
            ? view.ScaleFromGlobalAngle(view.Camera.Angle + view.XToViewAngle[stop], rwNormalAngle, rwDistance)
            : scale1;
        var offset = Fixed16.Mul(hyp, DoomTables.FineSin((int)(offAngle >> BamAngle.AngleToFineShift)));

        if (diff < BamAngle.Ang180)
            offset = -offset;

        return new(
            scale1,
            scale2,
            stop > start ? (scale2 - scale1) / (stop - start) : 0,
            rwDistance,
            offset + side.TextureOffset.X + seg.Offset,
            BamAngle.Ang90 + view.Camera.Angle - rwNormalAngle);
    }

    /// <summary>Computes directional fake-contrast wall lighting band for <paramref name="seg"/>.</summary>
    public int ComputeLightBand(LevelSector front, in LevelSeg seg)
    {
        var band = (front.Metrics.LightLevel >> BspViewContext.LightSegShift) + view.Camera.ExtraLight;
        var v1 = map.Vertexes[seg.V1];
        var v2 = map.Vertexes[seg.V2];

        if (v1.Y == v2.Y)
            band--;
        else if (v1.X == v2.X)
            band++;

        return band;
    }

    /// <summary>Prepares vertical texture tiers, visplane marks, and sprite silhouette clips for one seg span.</summary>
    public BspWallTiers Prepare(
        in LevelLinedef line,
        in LevelSidedef side,
        LevelSector front,
        LevelSector? back,
        int start,
        int stop,
        List<short> openings,
        out BspDrawSeg ds)
    {
        ds = default;
        ds.Clips.TopClipOffset = -1;
        ds.Clips.BottomClipOffset = -1;
        ds.Clips.MaskedColOffset = -1;
        var vz = view.Camera.Position.Z;
        var t = new BspWallTiers
        {
            Heights = new()
            {
                WorldTop = front.Metrics.CeilingHeight - vz,
                WorldBottom = front.Metrics.FloorHeight - vz,
            },
        };

        if (back == null)
        {
            ConfigureSingleSided(line, side, front, vz, ref t, ref ds);
            return t;
        }

        ConfigureTwoSided(line, side, front, back, vz, start, stop, openings, ref t, ref ds);
        return t;
    }

    private void ConfigureSingleSided(
        in LevelLinedef line,
        in LevelSidedef side,
        LevelSector front,
        int vz,
        ref BspWallTiers t,
        ref BspDrawSeg ds)
    {
        t.Mid.Tex = map.TextureTranslation[side.MidTexture];
        t.MarkFloor = front.Metrics.FloorHeight < vz;
        t.MarkCeiling = front.Metrics.CeilingHeight > vz || front.Metrics.CeilingPic == map.SkyFlatIndex;
        t.Mid.TexMid = ((line.Flags & DoomLineFlags.DontPegBottom) != 0
            ? front.Metrics.FloorHeight + Fixed16.FromInt(wadContent.Textures.GetTexture(side.MidTexture).Height) - vz
            : t.Heights.WorldTop) + side.TextureOffset.Y;
        ds.Clips.Silhouette = BspDrawSeg.SilBoth;
        ds.Clips.TopClipOffset = -2;
        ds.Clips.BottomClipOffset = -3;
        ds.Clips.BottomSilHeight = int.MaxValue;
        ds.Clips.TopSilHeight = int.MinValue;
    }

    private void ConfigureTwoSided(
        in LevelLinedef line,
        in LevelSidedef side,
        LevelSector front,
        LevelSector back,
        int vz,
        int start,
        int stop,
        List<short> openings,
        ref BspWallTiers t,
        ref BspDrawSeg ds)
    {
        ConfigureTwoSidedClips(front, back, vz, ref ds);
        var worldHigh = back.Metrics.CeilingHeight - vz;
        var worldLow = back.Metrics.FloorHeight - vz;

        if (front.Metrics.CeilingPic == map.SkyFlatIndex && back.Metrics.CeilingPic == map.SkyFlatIndex)
            t.Heights.WorldTop = worldHigh;

        t.Heights.WorldHigh = worldHigh;
        t.Heights.WorldLow = worldLow;
        var closed = back.Metrics.CeilingHeight <= front.Metrics.FloorHeight
            || back.Metrics.FloorHeight >= front.Metrics.CeilingHeight;
        t.MarkFloor = (closed || worldLow != t.Heights.WorldBottom || back.Metrics.FloorPic != front.Metrics.FloorPic
            || back.Metrics.LightLevel != front.Metrics.LightLevel) && front.Metrics.FloorHeight < vz;
        t.MarkCeiling = (closed || worldHigh != t.Heights.WorldTop || back.Metrics.CeilingPic != front.Metrics.CeilingPic
            || back.Metrics.LightLevel != front.Metrics.LightLevel)
            && (front.Metrics.CeilingHeight > vz || front.Metrics.CeilingPic == map.SkyFlatIndex);

        if (worldHigh < t.Heights.WorldTop)
        {
            t.Top.Tex = map.TextureTranslation[side.TopTexture];
            t.Top.TexMid = ((line.Flags & DoomLineFlags.DontPegTop) != 0
                ? t.Heights.WorldTop
                : back.Metrics.CeilingHeight + Fixed16.FromInt(wadContent.Textures.GetTexture(side.TopTexture).Height) - vz)
                + side.TextureOffset.Y;
        }

        if (worldLow > t.Heights.WorldBottom)
        {
            t.Bottom.Tex = map.TextureTranslation[side.BottomTexture];
            t.Bottom.TexMid = ((line.Flags & DoomLineFlags.DontPegBottom) != 0
                ? t.Heights.WorldTop
                : worldLow) + side.TextureOffset.Y;
        }

        if (side.MidTexture != 0)
        {
            t.HasMasked = true;
            ds.Clips.MaskedColOffset = openings.Count;

            for (var i = 0; i <= stop - start; i++)
                openings.Add(short.MaxValue);
        }
    }

    private static void ConfigureTwoSidedClips(LevelSector front, LevelSector back, int vz, ref BspDrawSeg ds)
    {
        if (front.Metrics.FloorHeight > back.Metrics.FloorHeight)
        {
            ds.Clips.Silhouette |= BspDrawSeg.SilBottom;
            ds.Clips.BottomSilHeight = front.Metrics.FloorHeight;
        }
        else if (back.Metrics.FloorHeight > vz)
        {
            ds.Clips.Silhouette |= BspDrawSeg.SilBottom;
            ds.Clips.BottomSilHeight = int.MaxValue;
        }

        if (front.Metrics.CeilingHeight < back.Metrics.CeilingHeight)
        {
            ds.Clips.Silhouette |= BspDrawSeg.SilTop;
            ds.Clips.TopSilHeight = front.Metrics.CeilingHeight;
        }
        else if (back.Metrics.CeilingHeight < vz)
        {
            ds.Clips.Silhouette |= BspDrawSeg.SilTop;
            ds.Clips.TopSilHeight = int.MinValue;
        }

        if (back.Metrics.CeilingHeight <= front.Metrics.FloorHeight)
        {
            ds.Clips.BottomClipOffset = -3;
            ds.Clips.BottomSilHeight = int.MaxValue;
            ds.Clips.Silhouette |= BspDrawSeg.SilBottom;
        }

        if (back.Metrics.FloorHeight >= front.Metrics.CeilingHeight)
        {
            ds.Clips.TopClipOffset = -2;
            ds.Clips.TopSilHeight = int.MinValue;
            ds.Clips.Silhouette |= BspDrawSeg.SilTop;
        }
    }
}

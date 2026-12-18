namespace DoomRE;

/// <summary>1D horizontal <c>solidsegs</c> occlusion clipping and BSP frustum culling (<c>r_bsp.c</c>).</summary>
[Level]
public class BspSegPass(LevelMap map, BspViewContext view, BspWallColumnPass walls)
{
    private readonly List<Vec2i> solidSegs = [];
    private SegScratch active;

    /// <summary>Gets recorded visible drawsegs for the current frame.</summary>
    public List<BspDrawSeg> DrawSegs => walls.DrawSegs;
    /// <summary>Gets the shared openings clip-array storage referenced by drawseg offsets.</summary>
    public List<short> Openings => walls.Openings;
    /// <summary>Gets the full-screen bottom clip array.</summary>
    public short[] ScreenHeightArray => walls.ScreenHeightArray;
    /// <summary>Gets the full-screen top clip array (-1).</summary>
    public short[] NegOneArray => walls.NegOneArray;

    /// <summary>Resizes per-column clip buffers for viewport dimensions.</summary>
    public void Resize(Vec2i viewSize) => walls.Resize(viewSize);

    /// <summary>Clears solidsegs, drawsegs, openings, and vertical clip arrays at frame start.</summary>
    public void Clear()
    {
        var w = view.Camera.ViewSize.X;
        solidSegs.Clear();
        solidSegs.Add((-0x7FFFFFF, -1));
        solidSegs.Add((w, 0x7FFFFFF));
        walls.Clear();
    }

    /// <summary>Reads the recorded top sprite/masked clip bound at column <paramref name="x"/> for <paramref name="ds"/>.</summary>
    public short ReadTopClip(in BspDrawSeg ds, int x) => walls.ReadTopClip(in ds, x);

    /// <summary>Reads the recorded bottom sprite/masked clip bound at column <paramref name="x"/> for <paramref name="ds"/>.</summary>
    public short ReadBottomClip(in BspDrawSeg ds, int x) => walls.ReadBottomClip(in ds, x);

    /// <summary>Draws a masked midtexture range clipped against its drawseg's saved bounds.</summary>
    public void RenderMaskedSegRange(in BspDrawSeg ds, int x1, int x2) => walls.RenderMaskedSegRange(in ds, x1, x2);

    /// <summary>Tests a BSP child bounding box against the current 1D <c>solidsegs</c> occlusion list.</summary>
    public bool CheckBBox(Box2i box)
    {
        var vx = view.Camera.Position.X;
        var vy = view.Camera.Position.Y;
        var boxX = vx <= box.Min.X ? 0 : vx < box.Max.X ? 1 : 2;
        var boxY = vy >= box.Max.Y ? 0 : vy > box.Min.Y ? 1 : 2;
        var boxPos = (boxY << 2) + boxX;

        if (boxPos == 5)
            return true;

        var (p1, p2) = SelectBBoxCorners(box, boxPos);
        var angle1 = view.PointToAngle(p1) - view.Camera.Angle;
        var angle2 = view.PointToAngle(p2) - view.Camera.Angle;
        var span = angle1 - angle2;

        if (span >= BamAngle.Ang180)
            return true;

        if (!ClipAnglesToFrustum(ref angle1, ref angle2, span))
            return false;

        var sx1 = view.ViewAngleToX[(int)((angle1 + BamAngle.Ang90) >> BamAngle.AngleToFineShift)];
        var sx2 = view.ViewAngleToX[(int)((angle2 + BamAngle.Ang90) >> BamAngle.AngleToFineShift)];

        if (sx1 == sx2)
            return false;

        sx2--;
        var i = 0;

        while (solidSegs[i].Y < sx2)
            i++;

        return !(sx1 >= solidSegs[i].X && sx2 <= solidSegs[i].Y);
    }

    /// <summary>Clips one subsector seg against the frustum and 1D occlusion list, drawing visible walls.</summary>
    public void AddLine(int segIndex, LevelSector frontSector, ref BspVisplane? floorPlane, ref BspVisplane? ceilingPlane)
    {
        ref readonly var seg = ref map.Segs[segIndex];
        var angle1 = view.PointToAngle(map.Vertexes[seg.V1]);
        var angle2 = view.PointToAngle(map.Vertexes[seg.V2]);
        var span = angle1 - angle2;

        if (span >= BamAngle.Ang180)
            return;

        active.RwAngle1 = angle1;
        angle1 -= view.Camera.Angle;
        angle2 -= view.Camera.Angle;

        if (!ClipAnglesToFrustum(ref angle1, ref angle2, span))
            return;

        var x1 = view.ViewAngleToX[(int)((angle1 + BamAngle.Ang90) >> BamAngle.AngleToFineShift)];
        var x2 = view.ViewAngleToX[(int)((angle2 + BamAngle.Ang90) >> BamAngle.AngleToFineShift)];

        if (x1 == x2)
            return;

        active.SegIndex = segIndex;
        active.FrontSector = frontSector;
        active.BackSector = seg.BackSector >= 0 ? map.Sectors[seg.BackSector] : null;
        active.FloorPlane = floorPlane;
        active.CeilingPlane = ceilingPlane;

        if (IsSolidSeg(frontSector, active.BackSector))
            ClipSolidWallSegment(x1, x2 - 1);
        else if (!IsInvisibleTriggerLine(seg, frontSector, active.BackSector!))
            ClipPassWallSegment(x1, x2 - 1);

        floorPlane = active.FloorPlane;
        ceilingPlane = active.CeilingPlane;
    }

    private void ClipSolidWallSegment(int first, int last)
    {
        var start = 0;

        while (solidSegs[start].Y < first - 1)
            start++;

        if (first < solidSegs[start].X)
        {
            if (last < solidSegs[start].X - 1)
            {
                EmitRange(first, last);
                solidSegs.Insert(start, (first, last));
                return;
            }

            EmitRange(first, solidSegs[start].X - 1);
            solidSegs[start] = (first, solidSegs[start].Y);
        }

        if (last <= solidSegs[start].Y)
            return;

        var next = start;

        while (last >= solidSegs[next + 1].X - 1)
        {
            EmitRange(solidSegs[next].Y + 1, solidSegs[next + 1].X - 1);
            next++;

            if (last <= solidSegs[next].Y)
            {
                solidSegs[start] = (solidSegs[start].X, solidSegs[next].Y);
                CrunchSolidSegs(start, next);
                return;
            }
        }

        EmitRange(solidSegs[next].Y + 1, last);
        solidSegs[start] = (solidSegs[start].X, last);
        CrunchSolidSegs(start, next);
    }

    private void ClipPassWallSegment(int first, int last)
    {
        var start = 0;

        while (solidSegs[start].Y < first - 1)
            start++;

        if (first < solidSegs[start].X)
        {
            if (last < solidSegs[start].X - 1)
            {
                EmitRange(first, last);
                return;
            }

            EmitRange(first, solidSegs[start].X - 1);
        }

        if (last <= solidSegs[start].Y)
            return;

        while (last >= solidSegs[start + 1].X - 1)
        {
            EmitRange(solidSegs[start].Y + 1, solidSegs[start + 1].X - 1);
            start++;

            if (last <= solidSegs[start].Y)
                return;
        }

        EmitRange(solidSegs[start].Y + 1, last);
    }

    private void EmitRange(int start, int stop) => walls.StoreWallRange(
        active.SegIndex,
        active.RwAngle1,
        active.FrontSector!,
        active.BackSector,
        ref active.FloorPlane,
        ref active.CeilingPlane,
        start,
        stop);

    private void CrunchSolidSegs(int start, int next)
    {
        if (next > start)
            solidSegs.RemoveRange(start + 1, next - start);
    }

    private bool ClipAnglesToFrustum(ref uint angle1, ref uint angle2, uint span)
    {
        var clip = view.ClipAngle;
        var clip2 = clip * 2u;
        var tspan = angle1 + clip;

        if (tspan > clip2)
        {
            if (tspan - clip2 >= span)
                return false;

            angle1 = clip;
        }

        tspan = clip - angle2;

        if (tspan > clip2)
        {
            if (tspan - clip2 >= span)
                return false;

            angle2 = 0u - clip;
        }

        return true;
    }

    private static bool IsSolidSeg(LevelSector front, LevelSector? back) =>
        back == null
        || back.Metrics.CeilingHeight <= front.Metrics.FloorHeight
        || back.Metrics.FloorHeight >= front.Metrics.CeilingHeight;

    private bool IsInvisibleTriggerLine(in LevelSeg seg, LevelSector front, LevelSector back) =>
        back.Metrics.CeilingHeight == front.Metrics.CeilingHeight
        && back.Metrics.FloorHeight == front.Metrics.FloorHeight
        && back.Metrics.CeilingPic == front.Metrics.CeilingPic
        && back.Metrics.FloorPic == front.Metrics.FloorPic
        && back.Metrics.LightLevel == front.Metrics.LightLevel
        && map.Sidedefs[seg.Sidedef].MidTexture == 0;

    private static (Vec2i P1, Vec2i P2) SelectBBoxCorners(Box2i b, int boxPos) => boxPos switch
    {
        0 => ((b.Max.X, b.Max.Y), (b.Min.X, b.Min.Y)),
        1 => ((b.Max.X, b.Max.Y), (b.Min.X, b.Max.Y)),
        2 => ((b.Max.X, b.Min.Y), (b.Min.X, b.Max.Y)),
        4 => ((b.Min.X, b.Max.Y), (b.Min.X, b.Min.Y)),
        6 => ((b.Max.X, b.Min.Y), (b.Max.X, b.Max.Y)),
        8 => ((b.Min.X, b.Max.Y), (b.Max.X, b.Min.Y)),
        9 => ((b.Min.X, b.Min.Y), (b.Max.X, b.Min.Y)),
        _ => ((b.Min.X, b.Min.Y), (b.Max.X, b.Max.Y)),
    };

    private struct SegScratch
    {
        public int SegIndex;
        public uint RwAngle1;
        public LevelSector? FrontSector;
        public LevelSector? BackSector;
        public BspVisplane? FloorPlane;
        public BspVisplane? CeilingPlane;
    }
}

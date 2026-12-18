namespace DoomRE;

/// <summary>Geometry, blockmap raycasting, BSP line-of-sight, and sector-neighbor queries (<c>p_maputl.c</c>/<c>p_sight.c</c>).</summary>
[Level]
public class LevelGeomQueries(LevelMap map, LevelPathTraverse pathTraverse)
{
    private SightState sight;

    /// <summary>Gets the active ray origin during a <see cref="PathTraverse"/> callback.</summary>
    public Vec2i TraceOrigin => pathTraverse.TraceOrigin;
    /// <summary>Gets the active ray delta during a <see cref="PathTraverse"/> callback.</summary>
    public Vec2i TraceDelta => pathTraverse.TraceDelta;

    /// <summary>Computes the vertical opening between front and back sectors of <paramref name="lineIndex"/>.</summary>
    public LevelLineOpening LineOpening(int lineIndex)
    {
        ref readonly var line = ref map.Linedefs[lineIndex];

        if (line.Sides.LeftSidedef < 0 || line.Sides.BackSector < 0)
            return new(0, 0, 0, 0);

        var front = map.Sectors[line.Sides.FrontSector].Metrics;
        var back = map.Sectors[line.Sides.BackSector].Metrics;
        var openTop = Math.Min(front.CeilingHeight, back.CeilingHeight);
        var openBottom = Math.Max(front.FloorHeight, back.FloorHeight);
        var lowFloor = Math.Min(front.FloorHeight, back.FloorHeight);
        return new(openTop, openBottom, openTop - openBottom, lowFloor);
    }

    /// <summary>Returns 0 (front), 1 (back), or -1 (straddling) for <paramref name="box"/> relative to <paramref name="line"/>.</summary>
    public int BoxOnLineSide(Box2i box, in LevelLinedef line)
    {
        var v1 = map.Vertexes[line.Geo.V1];
        int p1;
        int p2;

        switch (line.Geo.SlopeType)
        {
            case DoomSlopeType.Horizontal:
                p1 = box.Max.Y > v1.Y ? 1 : 0;
                p2 = box.Min.Y > v1.Y ? 1 : 0;

                if (line.Geo.Delta.X < 0)
                {
                    p1 ^= 1;
                    p2 ^= 1;
                }

                break;

            case DoomSlopeType.Vertical:
                p1 = box.Max.X < v1.X ? 1 : 0;
                p2 = box.Min.X < v1.X ? 1 : 0;

                if (line.Geo.Delta.Y < 0)
                {
                    p1 ^= 1;
                    p2 ^= 1;
                }

                break;

            case DoomSlopeType.Positive:
                p1 = Fixed16.PointOnSide((box.Min.X, box.Max.Y), v1, line.Geo.Delta);
                p2 = Fixed16.PointOnSide((box.Max.X, box.Min.Y), v1, line.Geo.Delta);
                break;

            default:
                p1 = Fixed16.PointOnSide((box.Max.X, box.Max.Y), v1, line.Geo.Delta);
                p2 = Fixed16.PointOnSide((box.Min.X, box.Min.Y), v1, line.Geo.Delta);
                break;
        }

        return p1 == p2 ? p1 : -1;
    }

    /// <summary>
    /// Computes the 16.16 fractional intersection along ray (<paramref name="o2"/>, <paramref name="d2"/>)
    /// against (<paramref name="o1"/>, <paramref name="d1"/>).
    /// </summary>
    public int InterceptVector(Vec2i o2, Vec2i d2, Vec2i o1, Vec2i d1) => ComputeInterceptVector(o2, d2, o1, d1);

    /// <summary>Static 16.16 fractional intersection along ray (<paramref name="o2"/>, <paramref name="d2"/>).</summary>
    public static int ComputeInterceptVector(Vec2i o2, Vec2i d2, Vec2i o1, Vec2i d1)
    {
        var den = Fixed16.Mul(d1.Y >> 8, d2.X) - Fixed16.Mul(d1.X >> 8, d2.Y);

        if (den == 0)
            return 0;

        var num = Fixed16.Mul((o1.X - o2.X) >> 8, d1.Y) + Fixed16.Mul((o2.Y - o1.Y) >> 8, d1.X);
        return Fixed16.Div(num, den);
    }

    /// <summary>
    /// Traces a ray across the blockmap and invokes <paramref name="callback"/> in nearest-first order (<c>P_PathTraverse</c>).
    /// </summary>
    public bool PathTraverse(Vec2i start, Vec2i end, LevelTraceFlags flags, Func<LevelIntercept, bool> callback) =>
        pathTraverse.Traverse(start, end, flags, callback);

    /// <summary>Tests unobstructed line-of-sight between <paramref name="t1"/> and <paramref name="t2"/> (<c>P_CheckSight</c>).</summary>
    public bool CheckSight(EntMutIdx t1, EntMutIdx t2)
    {
        if (map.IsRejected(t1.Sector, t2.Sector))
            return false;

        map.ValidCount++;
        var p1 = t1.Position;
        var p2 = t2.Position;
        var eyeZ = p1.Z + t1.Height - (t1.Height >> 2);
        sight = new()
        {
            Origin = (p1.X, p1.Y),
            Delta = (p2.X - p1.X, p2.Y - p1.Y),
            StartZ = eyeZ,
            TopSlope = p2.Z + t2.Height - eyeZ,
            BottomSlope = p2.Z - eyeZ,
        };
        return map.Nodes.Length == 0
            ? CrossSubsector(0)
            : CrossBspNode(map.Nodes.Length - 1);
    }

    /// <summary>Finds the lowest floor height among sectors adjoining <paramref name="sector"/>.</summary>
    public int FindLowestFloorSurrounding(LevelSector sector) =>
        AggregateNeighbors(sector, sector.Metrics.FloorHeight, static (acc, o) => Math.Min(acc, o.Metrics.FloorHeight));

    /// <summary>Finds the highest floor height among sectors adjoining <paramref name="sector"/>.</summary>
    public int FindHighestFloorSurrounding(LevelSector sector) =>
        AggregateNeighbors(sector, -500 * Fixed16.FracUnit, static (acc, o) => Math.Max(acc, o.Metrics.FloorHeight));

    /// <summary>Finds the lowest neighboring floor strictly higher than <paramref name="currentHeight"/>.</summary>
    public int FindNextHighestFloor(LevelSector sector, int currentHeight)
    {
        var min = int.MaxValue;

        foreach (var lineIdx in sector.Lines)
        {
            var other = GetNextSector(lineIdx, sector.Index);

            if (other != null && other.Metrics.FloorHeight > currentHeight && other.Metrics.FloorHeight < min)
                min = other.Metrics.FloorHeight;
        }

        return min == int.MaxValue ? currentHeight : min;
    }

    /// <summary>Finds the lowest ceiling height among sectors adjoining <paramref name="sector"/>.</summary>
    public int FindLowestCeilingSurrounding(LevelSector sector) =>
        AggregateNeighbors(sector, int.MaxValue, static (acc, o) => Math.Min(acc, o.Metrics.CeilingHeight));

    /// <summary>Finds the highest ceiling height among sectors adjoining <paramref name="sector"/>.</summary>
    public int FindHighestCeilingSurrounding(LevelSector sector) =>
        AggregateNeighbors(sector, 0, static (acc, o) => Math.Max(acc, o.Metrics.CeilingHeight));

    /// <summary>Finds the minimum light level among sectors adjoining <paramref name="sector"/>.</summary>
    public int FindMinSurroundingLight(LevelSector sector, int max) =>
        AggregateNeighbors(sector, max, static (acc, o) => Math.Min(acc, o.Metrics.LightLevel));

    private int AggregateNeighbors(LevelSector sector, int seed, Func<int, LevelSector, int> combine)
    {
        var acc = seed;

        foreach (var lineIdx in sector.Lines)
        {
            var other = GetNextSector(lineIdx, sector.Index);

            if (other != null)
                acc = combine(acc, other);
        }

        return acc;
    }

    /// <summary>Returns the sector on the opposite side of two-sided <paramref name="lineIndex"/>, or null.</summary>
    public LevelSector? GetNextSector(int lineIndex, int sectorIndex)
    {
        ref readonly var line = ref map.Linedefs[lineIndex];

        if ((line.Flags & DoomLineFlags.TwoSided) == 0 || line.Sides.BackSector < 0)
            return null;

        return line.Sides.FrontSector == sectorIndex
            ? map.Sectors[line.Sides.BackSector]
            : map.Sectors[line.Sides.FrontSector];
    }

    private bool CrossBspNode(int nodeNum)
    {
        if ((nodeNum & WadMapNode.SubsectorFlag) != 0)
            return CrossSubsector(nodeNum == -1 ? 0 : nodeNum & ~WadMapNode.SubsectorFlag);

        ref readonly var node = ref map.Nodes[nodeNum];
        var side = SightDivlineSide(sight.Origin, node.Origin, node.Delta);

        if (side == 2)
            side = 0;

        if (!CrossBspNode(side == 0 ? node.RightChild : node.LeftChild))
            return false;

        if (side == SightDivlineSide(sight.Origin + sight.Delta, node.Origin, node.Delta))
            return true;

        return CrossBspNode(side == 0 ? node.LeftChild : node.RightChild);
    }

    private bool CrossSubsector(int subsectorIndex)
    {
        ref readonly var sub = ref map.Subsectors[subsectorIndex];
        var end = sub.FirstSeg + sub.SegCount;

        for (var i = sub.FirstSeg; i < end; i++)
        {
            ref var line = ref map.Linedefs[map.Segs[i].Linedef];

            if (line.ValidCount == map.ValidCount)
                continue;

            line.ValidCount = map.ValidCount;

            if (!CheckSightLine(in line))
                return false;
        }

        return true;
    }

    private bool CheckSightLine(in LevelLinedef line)
    {
        var v1 = map.Vertexes[line.Geo.V1];
        var v2 = map.Vertexes[line.Geo.V2];

        if (SightDivlineSide(v1, sight.Origin, sight.Delta)
            == SightDivlineSide(v2, sight.Origin, sight.Delta))
            return true;

        if (SightDivlineSide(sight.Origin, v1, line.Geo.Delta)
            == SightDivlineSide(sight.Origin + sight.Delta, v1, line.Geo.Delta))
            return true;

        if ((line.Flags & DoomLineFlags.TwoSided) == 0 || line.Sides.BackSector < 0)
            return false;

        var front = map.Sectors[line.Sides.FrontSector].Metrics;
        var back = map.Sectors[line.Sides.BackSector].Metrics;

        if (front.FloorHeight == back.FloorHeight && front.CeilingHeight == back.CeilingHeight)
            return true;

        var openTop = Math.Min(front.CeilingHeight, back.CeilingHeight);
        var openBottom = Math.Max(front.FloorHeight, back.FloorHeight);

        if (openBottom >= openTop)
            return false;

        var frac = ComputeInterceptVector(sight.Origin, sight.Delta, v1, line.Geo.Delta);

        if (front.FloorHeight != back.FloorHeight)
            sight.BottomSlope = Math.Max(sight.BottomSlope, Fixed16.Div(openBottom - sight.StartZ, frac));

        if (front.CeilingHeight != back.CeilingHeight)
            sight.TopSlope = Math.Min(sight.TopSlope, Fixed16.Div(openTop - sight.StartZ, frac));

        return sight.TopSlope > sight.BottomSlope;
    }

    private static int SightDivlineSide(Vec2i point, Vec2i origin, Vec2i delta)
    {
        if (delta.X == 0)
        {
            if (point.X == origin.X)
                return 2;

            return point.X <= origin.X ? (delta.Y > 0 ? 1 : 0) : (delta.Y < 0 ? 1 : 0);
        }

        if (delta.Y == 0)
        {
            if (point.X == origin.Y)
                return 2;

            return point.Y <= origin.Y ? (delta.X < 0 ? 1 : 0) : (delta.X > 0 ? 1 : 0);
        }

        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;
        var left = (delta.Y >> Fixed16.FracBits) * (dx >> Fixed16.FracBits);
        var right = (dy >> Fixed16.FracBits) * (delta.X >> Fixed16.FracBits);
        return right < left ? 0 : left == right ? 2 : 1;
    }

    private struct SightState
    {
        public Vec2i Origin;
        public Vec2i Delta;
        public int StartZ;
        public int TopSlope;
        public int BottomSlope;
    }
}

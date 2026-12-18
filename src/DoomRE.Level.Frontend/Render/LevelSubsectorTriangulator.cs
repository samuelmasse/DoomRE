namespace DoomRE;

/// <summary>Builds closed convex floor and ceiling triangles for every BSP subsector, resolving self-referencing sectors.</summary>
[Level]
public class LevelSubsectorTriangulator(LevelMap map)
{
    private const double MapPadding = 64.0;
    private const double Epsilon = 1e-4;
    private const double MinPolyArea = 0.25;

    /// <summary>Triangulates all floor and ceiling subsectors into <paramref name="output"/>.</summary>
    public void BuildFlats(List<GpuWorldVertex> output)
    {
        if (map.Subsectors.Length == 0)
            return;

        var selfRef = DetectSelfReferencingSectors();
        var hostSectors = ResolveSelfRefHosts(selfRef);
        var rootPoly = BuildMapBoundsPolygon();

        if (map.Nodes.Length > 0)
            TraverseNode(map.Nodes.Length - 1, rootPoly, hostSectors, output);
        else EmitSubsector(0, rootPoly, hostSectors, output);
    }

    /// <summary>Returns a per-sector mask marking vanilla self-referencing trick sectors (invisible bridges / deep water).</summary>
    public bool[] DetectSelfReferencingSectors()
    {
        var count = map.Sectors.Length;
        var hasNormalLine = new bool[count];
        var hasSelfRefLine = new bool[count];

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref readonly var line = ref map.Linedefs[i];
            var fs = line.Sides.FrontSector;
            var bs = line.Sides.BackSector;

            if (fs >= 0 && fs == bs)
                hasSelfRefLine[fs] = true;
            else
            {
                if (fs >= 0)
                    hasNormalLine[fs] = true;

                if (bs >= 0)
                    hasNormalLine[bs] = true;
            }
        }

        var result = new bool[count];

        for (var i = 0; i < count; i++)
            result[i] = hasSelfRefLine[i] && !hasNormalLine[i];

        return result;
    }

    private int[] ResolveSelfRefHosts(bool[] selfRef)
    {
        var hosts = new int[map.Sectors.Length];

        for (var i = 0; i < hosts.Length; i++)
            hosts[i] = i;

        for (var s = 0; s < hosts.Length; s++)
        {
            if (!selfRef[s])
                continue;

            hosts[s] = FindEnclosingSector(s, selfRef);
        }

        return hosts;
    }

    private int FindEnclosingSector(int sectorIdx, bool[] selfRef)
    {
        var lines = map.Sectors[sectorIdx].Lines;

        if (lines.Length == 0)
            return sectorIdx;

        var v1 = map.Vertexes[map.Linedefs[lines[0]].Geo.V1];
        var best = sectorIdx;
        var bestDistSq = double.MaxValue;
        var sx = v1.X / (double)Fixed16.FracUnit;
        var sy = v1.Y / (double)Fixed16.FracUnit;

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref readonly var line = ref map.Linedefs[i];
            var cand = line.Sides.FrontSector >= 0 && !selfRef[line.Sides.FrontSector]
                ? line.Sides.FrontSector
                : (line.Sides.BackSector >= 0 && !selfRef[line.Sides.BackSector] ? line.Sides.BackSector : -1);

            if (cand < 0)
                continue;

            var a = map.Vertexes[line.Geo.V1];
            var b = map.Vertexes[line.Geo.V2];
            var mx = (a.X + b.X) * 0.5 / Fixed16.FracUnit;
            var my = (a.Y + b.Y) * 0.5 / Fixed16.FracUnit;
            var dx = mx - sx;
            var dy = my - sy;
            var distSq = dx * dx + dy * dy;

            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = cand;
            }
        }

        return best;
    }

    private List<Vec2d> BuildMapBoundsPolygon()
    {
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;

        for (var i = 0; i < map.Vertexes.Length; i++)
        {
            var x = map.Vertexes[i].X / (double)Fixed16.FracUnit;
            var y = map.Vertexes[i].Y / (double)Fixed16.FracUnit;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        if (minX > maxX)
            return [];

        minX -= MapPadding;
        minY -= MapPadding;
        maxX += MapPadding;
        maxY += MapPadding;
        return [(minX, minY), (maxX, minY), (maxX, maxY), (minX, maxY)];
    }

    private void TraverseNode(int nodeNum, List<Vec2d> poly, int[] hostSectors, List<GpuWorldVertex> output)
    {
        if (poly.Count < 3)
            return;

        if ((nodeNum & WadMapNode.SubsectorFlag) != 0)
        {
            EmitSubsector(nodeNum == -1 ? 0 : nodeNum & ~WadMapNode.SubsectorFlag, poly, hostSectors, output);
            return;
        }

        ref readonly var node = ref map.Nodes[nodeNum];
        var origin = new Vec2d(node.Origin.X / (double)Fixed16.FracUnit, node.Origin.Y / (double)Fixed16.FracUnit);
        var delta = new Vec2d(node.Delta.X / (double)Fixed16.FracUnit, node.Delta.Y / (double)Fixed16.FracUnit);
        var rightPoly = ClipHalfPlane(poly, origin, delta, true);
        var leftPoly = ClipHalfPlane(poly, origin, delta, false);
        TraverseNode(node.RightChild, rightPoly, hostSectors, output);
        TraverseNode(node.LeftChild, leftPoly, hostSectors, output);
    }

    private void EmitSubsector(int subIndex, List<Vec2d> cellPoly, int[] hostSectors, List<GpuWorldVertex> output)
    {
        if ((uint)subIndex >= (uint)map.Subsectors.Length)
            return;

        ref readonly var sub = ref map.Subsectors[subIndex];

        if (sub.SegCount <= 0)
            return;

        var clipped = cellPoly;
        var end = sub.FirstSeg + sub.SegCount;

        for (var i = sub.FirstSeg; i < end; i++)
        {
            ref readonly var seg = ref map.Segs[i];
            var v1 = map.Vertexes[seg.V1];
            var v2 = map.Vertexes[seg.V2];
            var origin = new Vec2d(v1.X / (double)Fixed16.FracUnit, v1.Y / (double)Fixed16.FracUnit);
            var delta = new Vec2d((v2.X - v1.X) / (double)Fixed16.FracUnit, (v2.Y - v1.Y) / (double)Fixed16.FracUnit);

            if (delta.X * delta.X + delta.Y * delta.Y < Epsilon)
                continue;

            var next = ClipHalfPlane(clipped, origin, delta, true);

            if (next.Count >= 3)
                clipped = next;
        }

        if (clipped.Count < 3)
            return;

        var area = ComputeSignedArea(clipped);

        if (Math.Abs(area) < MinPolyArea)
            return;

        if (area < 0.0)
            clipped.Reverse();

        var sectorId = (uint)sub.Sector < (uint)hostSectors.Length ? hostSectors[sub.Sector] : sub.Sector;
        EmitFanTriangles(clipped, sectorId, output);
    }

    private static void EmitFanTriangles(List<Vec2d> ccwPoly, int sectorId, List<GpuWorldVertex> output)
    {
        var p0 = new Vec2((float)ccwPoly[0].X, (float)ccwPoly[0].Y);
        var secIds = new Vec2i(sectorId, -1);
        var floorKind = new Vec2u(0u, GpuWorldVertex.KindFloor);
        var ceilKind = new Vec2u(0u, GpuWorldVertex.KindCeiling);

        for (var i = 1; i < ccwPoly.Count - 1; i++)
        {
            var p1 = new Vec2((float)ccwPoly[i].X, (float)ccwPoly[i].Y);
            var p2 = new Vec2((float)ccwPoly[i + 1].X, (float)ccwPoly[i + 1].Y);

            output.Add(new(p0, Vec2.Zero, secIds, floorKind));
            output.Add(new(p1, Vec2.Zero, secIds, floorKind));
            output.Add(new(p2, Vec2.Zero, secIds, floorKind));

            output.Add(new(p0, Vec2.Zero, secIds, ceilKind));
            output.Add(new(p2, Vec2.Zero, secIds, ceilKind));
            output.Add(new(p1, Vec2.Zero, secIds, ceilKind));
        }
    }

    private static List<Vec2d> ClipHalfPlane(List<Vec2d> poly, Vec2d origin, Vec2d delta, bool keepRight)
    {
        var result = new List<Vec2d>(poly.Count + 2);
        var len = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);

        if (len < Epsilon)
            return poly;

        var invLen = 1.0 / len;
        var sign = keepRight ? 1.0 : -1.0;

        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            var da = ((a.X - origin.X) * delta.Y - (a.Y - origin.Y) * delta.X) * invLen * sign;
            var db = ((b.X - origin.X) * delta.Y - (b.Y - origin.Y) * delta.X) * invLen * sign;
            var aIn = da >= -Epsilon;
            var bIn = db >= -Epsilon;

            if (aIn)
                AddUnique(result, a);

            if (aIn != bIn)
            {
                var denom = da - db;

                if (Math.Abs(denom) > 1e-12)
                {
                    var t = Math.Clamp(da / denom, 0.0, 1.0);
                    AddUnique(result, new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                }
            }
        }

        if (result.Count >= 2 && IsNear(result[0], result[^1]))
            result.RemoveAt(result.Count - 1);

        return result;
    }

    private static void AddUnique(List<Vec2d> list, Vec2d pt)
    {
        if (list.Count == 0 || !IsNear(list[^1], pt))
            list.Add(pt);
    }

    private static bool IsNear(Vec2d a, Vec2d b) =>
        Math.Abs(a.X - b.X) < 1e-3 && Math.Abs(a.Y - b.Y) < 1e-3;

    private static double ComputeSignedArea(List<Vec2d> poly)
    {
        var sum = 0.0;

        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }

        return sum * 0.5;
    }
}

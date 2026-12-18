namespace DoomRE;

/// <summary>Blockmap DDA ray traversal collecting line and Ent intercepts in nearest-first order (<c>P_PathTraverse</c>).</summary>
[Level]
public class LevelPathTraverse(LevelMap map, LevelThinkerOrder thinkers, LevelThingLinks links)
{
    private const int MapBlockSize = 128 * Fixed16.FracUnit;

    private readonly List<LevelIntercept> intercepts = [];
    private Vec2i traceOrigin;
    private Vec2i traceDelta;

    /// <summary>Gets the active ray origin during a <see cref="Traverse"/> callback.</summary>
    public Vec2i TraceOrigin => traceOrigin;
    /// <summary>Gets the active ray delta during a <see cref="Traverse"/> callback.</summary>
    public Vec2i TraceDelta => traceDelta;

    /// <summary>
    /// Traces a ray across the blockmap and invokes <paramref name="callback"/> in nearest-first order (<c>P_PathTraverse</c>).
    /// </summary>
    public bool Traverse(Vec2i start, Vec2i end, LevelTraceFlags flags, Func<LevelIntercept, bool> callback)
    {
        map.ValidCount++;
        intercepts.Clear();
        var org = map.BlockmapOrigin;
        var x1 = ((start.X - org.X) & (MapBlockSize - 1)) == 0 ? start.X + Fixed16.FracUnit : start.X;
        var y1 = ((start.Y - org.Y) & (MapBlockSize - 1)) == 0 ? start.Y + Fixed16.FracUnit : start.Y;
        traceOrigin = (x1, y1);
        traceDelta = (end.X - x1, end.Y - y1);

        var rel1 = new Vec2i(x1 - org.X, y1 - org.Y);
        var rel2 = new Vec2i(end.X - org.X, end.Y - org.Y);
        var t1 = new Vec2i(rel1.X >> LevelMap.MapBlockShift, rel1.Y >> LevelMap.MapBlockShift);
        var t2 = new Vec2i(rel2.X >> LevelMap.MapBlockShift, rel2.Y >> LevelMap.MapBlockShift);
        var yInt = ComputeAxisDda(rel1.X, rel2.X, rel1.Y, rel2.Y, t1.X, t2.X, out var mapXStep, out var yStep);
        var xInt = ComputeAxisDda(rel1.Y, rel2.Y, rel1.X, rel2.X, t1.Y, t2.Y, out var mapYStep, out var xStep);

        if (!StepBlockmapCells(t1, t2, (mapXStep, mapYStep), (xStep, yStep), (xInt, yInt), flags))
            return false;

        return TraverseCollected(callback);
    }

    private bool StepBlockmapCells(
        Vec2i t1,
        Vec2i t2,
        Vec2i mapStep,
        Vec2i fracStep,
        Vec2i intercept,
        LevelTraceFlags flags)
    {
        var mapX = t1.X;
        var mapY = t1.Y;
        var xInt = intercept.X;
        var yInt = intercept.Y;
        var earlyOut = (flags & LevelTraceFlags.EarlyOut) != 0;

        for (var count = 0; count < 64; count++)
        {
            if ((flags & LevelTraceFlags.AddLines) != 0 && !CollectBlockLines(mapX, mapY, earlyOut))
                return false;

            if ((flags & LevelTraceFlags.AddThings) != 0)
                CollectBlockThings(mapX, mapY);

            if (mapX == t2.X && mapY == t2.Y)
                break;

            if ((yInt >> Fixed16.FracBits) == mapY)
            {
                yInt += fracStep.Y;
                mapX += mapStep.X;
            }
            else if ((xInt >> Fixed16.FracBits) == mapX)
            {
                xInt += fracStep.X;
                mapY += mapStep.Y;
            }
        }

        return true;
    }

    private bool CollectBlockLines(int bx, int by, bool earlyOut)
    {
        var grid = map.Blockmap.GridSize;

        if ((uint)bx >= (uint)grid.X || (uint)by >= (uint)grid.Y)
            return true;

        var vc = map.ValidCount;

        foreach (var lineIdx in map.Blockmap.GetCellLines(bx, by))
        {
            ref var line = ref map.Linedefs[lineIdx];

            if (line.ValidCount == vc)
                continue;

            line.ValidCount = vc;

            if (!TryAddLineIntercept(lineIdx, in line, earlyOut))
                return false;
        }

        return true;
    }

    private bool TryAddLineIntercept(int lineIdx, in LevelLinedef line, bool earlyOut)
    {
        var v1 = map.Vertexes[line.Geo.V1];
        var v2 = map.Vertexes[line.Geo.V2];
        int s1;
        int s2;

        if (Math.Abs(traceDelta.X) > Fixed16.FromInt(16) || Math.Abs(traceDelta.Y) > Fixed16.FromInt(16))
        {
            s1 = Fixed16.PointOnDivlineSide(v1, traceOrigin, traceDelta);
            s2 = Fixed16.PointOnDivlineSide(v2, traceOrigin, traceDelta);
        }
        else
        {
            s1 = Fixed16.PointOnSide(traceOrigin, v1, line.Geo.Delta);
            s2 = Fixed16.PointOnSide(traceOrigin + traceDelta, v1, line.Geo.Delta);
        }

        if (s1 == s2)
            return true;

        var frac = LevelGeomQueries.ComputeInterceptVector(traceOrigin, traceDelta, v1, line.Geo.Delta);

        if (frac < 0)
            return true;

        if (earlyOut && frac < Fixed16.FracUnit && line.Sides.BackSector < 0)
            return false;

        intercepts.Add(new(frac, true, lineIdx));
        return true;
    }

    private void CollectBlockThings(int bx, int by)
    {
        var grid = map.Blockmap.GridSize;

        if ((uint)bx >= (uint)grid.X || (uint)by >= (uint)grid.Y)
            return;

        var positive = (traceDelta.X ^ traceDelta.Y) > 0;
        var list = links.GetBlockThings(bx, by);

        for (var i = list.Count - 1; i >= 0; i--)
        {
            var slot = list[i];

            if (!thinkers.TryGet(slot, out var ent))
                continue;

            var pos = ent.Position;
            var r = ent.Radius;
            var p1 = positive ? new Vec2i(pos.X - r, pos.Y + r) : new Vec2i(pos.X - r, pos.Y - r);
            var p2 = positive ? new Vec2i(pos.X + r, pos.Y - r) : new Vec2i(pos.X + r, pos.Y + r);

            if (Fixed16.PointOnDivlineSide(p1, traceOrigin, traceDelta)
                == Fixed16.PointOnDivlineSide(p2, traceOrigin, traceDelta))
                continue;

            var frac = LevelGeomQueries.ComputeInterceptVector(traceOrigin, traceDelta, p1, p2 - p1);

            if (frac >= 0)
                intercepts.Add(new(frac, false, slot));
        }
    }

    private bool TraverseCollected(Func<LevelIntercept, bool> callback)
    {
        var count = intercepts.Count;

        for (var step = 0; step < count; step++)
        {
            var bestIdx = -1;
            var bestFrac = int.MaxValue;

            for (var i = 0; i < count; i++)
            {
                if (intercepts[i].Frac < bestFrac)
                {
                    bestFrac = intercepts[i].Frac;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0 || bestFrac > Fixed16.FracUnit)
                return true;

            var hit = intercepts[bestIdx];
            intercepts[bestIdx] = hit with { Frac = int.MaxValue };

            if (!callback(hit))
                return false;
        }

        return true;
    }

    private static int ComputeAxisDda(
        int rel1,
        int rel2,
        int other1,
        int other2,
        int t1,
        int t2,
        out int mapStep,
        out int step)
    {
        int partial;

        if (t2 > t1)
        {
            mapStep = 1;
            partial = Fixed16.FracUnit - ((rel1 >> 7) & (Fixed16.FracUnit - 1));
            step = Fixed16.Div(other2 - other1, Math.Abs(rel2 - rel1));
        }
        else if (t2 < t1)
        {
            mapStep = -1;
            partial = (rel1 >> 7) & (Fixed16.FracUnit - 1);
            step = Fixed16.Div(other2 - other1, Math.Abs(rel2 - rel1));
        }
        else
        {
            mapStep = 0;
            partial = Fixed16.FracUnit;
            step = 256 * Fixed16.FracUnit;
        }

        return (other1 >> 7) + Fixed16.Mul(partial, step);
    }
}

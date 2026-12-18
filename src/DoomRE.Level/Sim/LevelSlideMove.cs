namespace DoomRE;

/// <summary>Player wall-sliding movement using DOOM's three-corner ray traces (<c>P_SlideMove</c>).</summary>
[Level]
public class LevelSlideMove(LevelMap map, LevelGeomQueries geom, LevelCollision collision)
{
    private const int StepHeight = 24 * Fixed16.FracUnit;

    private SlideState slide;

    /// <summary>Slides a blocked player along contacted walls using DOOM's three-corner ray traces (<c>P_SlideMove</c>).</summary>
    public void SlideMove(EntMutIdx mo, Action<int, int, EntMutIdx>? onCrossSpecial)
    {
        var hitCount = 0;

        while (true)
        {
            if (++hitCount == 3)
            {
                StairStep(mo, onCrossSpecial);
                return;
            }

            TraceSlideCorners(mo);

            if (slide.BestFrac == Fixed16.FracUnit + 1 || slide.BestLine < 0)
            {
                StairStep(mo, onCrossSpecial);
                return;
            }

            if (ApplySlideStep(mo, onCrossSpecial))
                return;
        }
    }

    private void TraceSlideCorners(EntMutIdx mo)
    {
        var pos = mo.Position;
        var mom = mo.Momentum;
        var leadX = mom.X > 0 ? pos.X + mo.Radius : pos.X - mo.Radius;
        var trailX = mom.X > 0 ? pos.X - mo.Radius : pos.X + mo.Radius;
        var leadY = mom.Y > 0 ? pos.Y + mo.Radius : pos.Y - mo.Radius;
        var trailY = mom.Y > 0 ? pos.Y - mo.Radius : pos.Y + mo.Radius;

        slide = new() { BestFrac = Fixed16.FracUnit + 1, BestLine = -1, Mover = mo };
        geom.PathTraverse((leadX, leadY), (leadX + mom.X, leadY + mom.Y), LevelTraceFlags.AddLines, SlideTraverse);
        geom.PathTraverse((trailX, leadY), (trailX + mom.X, leadY + mom.Y), LevelTraceFlags.AddLines, SlideTraverse);
        geom.PathTraverse((leadX, trailY), (leadX + mom.X, trailY + mom.Y), LevelTraceFlags.AddLines, SlideTraverse);
    }

    private bool ApplySlideStep(EntMutIdx mo, Action<int, int, EntMutIdx>? onCrossSpecial)
    {
        var mom = mo.Momentum;
        var frac = slide.BestFrac - 0x800;

        if (frac > 0)
        {
            var moveX = Fixed16.Mul(mom.X, frac);
            var moveY = Fixed16.Mul(mom.Y, frac);

            if (!collision.TryMove(mo, (mo.Position.X + moveX, mo.Position.Y + moveY), onCrossSpecial))
            {
                StairStep(mo, onCrossSpecial);
                return true;
            }
        }

        var remain = Fixed16.FracUnit - (frac + 0x800);

        if (remain > Fixed16.FracUnit)
            remain = Fixed16.FracUnit;

        if (remain <= 0)
            return true;

        var remX = Fixed16.Mul(mo.Momentum.X, remain);
        var remY = Fixed16.Mul(mo.Momentum.Y, remain);
        ProjectOntoSlideLine(slide.BestLine, ref remX, ref remY);
        mo.Momentum = (remX, remY, mo.Momentum.Z);
        return collision.TryMove(mo, (mo.Position.X + remX, mo.Position.Y + remY), onCrossSpecial);
    }

    private bool SlideTraverse(LevelIntercept hit)
    {
        if (!hit.IsLine)
            return true;

        ref readonly var line = ref map.Linedefs[hit.Index];

        if ((line.Flags & DoomLineFlags.TwoSided) == 0)
        {
            var pos = (slide.Mover.Position.X, slide.Mover.Position.Y);

            if (Fixed16.PointOnSide(pos, map.Vertexes[line.Geo.V1], line.Geo.Delta) != 0)
                return true;
        }
        else
        {
            var open = geom.LineOpening(hit.Index);
            var mo = slide.Mover;

            if (open.OpenRange >= mo.Height && open.OpenTop - mo.Position.Z >= mo.Height
                && open.OpenBottom - mo.Position.Z <= StepHeight)
                return true;
        }

        if (hit.Frac < slide.BestFrac)
        {
            slide.BestFrac = hit.Frac;
            slide.BestLine = hit.Index;
        }

        return false;
    }

    private void ProjectOntoSlideLine(int lineIdx, ref int moveX, ref int moveY)
    {
        ref readonly var line = ref map.Linedefs[lineIdx];

        if (line.Geo.SlopeType == DoomSlopeType.Horizontal)
        {
            moveY = 0;
            return;
        }

        if (line.Geo.SlopeType == DoomSlopeType.Vertical)
        {
            moveX = 0;
            return;
        }

        var lineAngle = DoomTables.PointToAngle(line.Geo.Delta);
        var pos = (slide.Mover.Position.X, slide.Mover.Position.Y);

        if (Fixed16.PointOnSide(pos, map.Vertexes[line.Geo.V1], line.Geo.Delta) == 1)
            lineAngle += BamAngle.Ang180;

        var moveAngle = DoomTables.PointToAngle((moveX, moveY));
        var deltaAngle = moveAngle - lineAngle;

        if (deltaAngle > BamAngle.Ang180)
            deltaAngle += BamAngle.Ang180;

        var moveLen = Fixed16.ApproxDistance((moveX, moveY));
        var newLen = Fixed16.Mul(moveLen, DoomTables.Cos(deltaAngle));
        moveX = Fixed16.Mul(newLen, DoomTables.Cos(lineAngle));
        moveY = Fixed16.Mul(newLen, DoomTables.Sin(lineAngle));
    }

    private void StairStep(EntMutIdx mo, Action<int, int, EntMutIdx>? onCrossSpecial)
    {
        if (!collision.TryMove(mo, (mo.Position.X, mo.Position.Y + mo.Momentum.Y), onCrossSpecial))
            collision.TryMove(mo, (mo.Position.X + mo.Momentum.X, mo.Position.Y), onCrossSpecial);
    }

    private struct SlideState
    {
        public int BestFrac;
        public int BestLine;
        public EntMutIdx Mover;
    }
}

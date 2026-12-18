namespace DoomRE;

/// <summary>Hitscan auto-aim and line-attack ray traversal (<c>P_AimLineAttack</c>/<c>P_LineAttack</c>).</summary>
[Level]
public class LevelHitscan(
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelGeomQueries geom,
    LevelDamage damage)
{
    private const int DefaultSlope = 100 * Fixed16.FracUnit / 160;

    private AimState aim;

    /// <summary>Gets the last auto-aim target Ent slot from <see cref="AimLineAttack"/>, or -1.</summary>
    public int LastAimTargetSlot => aim.TargetSlot;

    /// <summary>
    /// Auto-aims along <paramref name="angle"/> up to <paramref name="distance"/>, returning vertical slope (<c>P_AimLineAttack</c>).
    /// </summary>
    public int AimLineAttack(EntMutIdx shooter, uint angle, int distance)
    {
        var start = (shooter.Position.X, shooter.Position.Y);
        var end = (
            start.X + (distance >> Fixed16.FracBits) * DoomTables.Cos(angle),
            start.Y + (distance >> Fixed16.FracBits) * DoomTables.Sin(angle));

        aim = new()
        {
            Shooter = shooter,
            Range = distance,
            ShootZ = shooter.Position.Z + (shooter.Height >> 1) + 8 * Fixed16.FracUnit,
            Slopes = (DefaultSlope, -DefaultSlope, 0),
            TargetSlot = -1,
        };
        geom.PathTraverse(start, end, LevelTraceFlags.AddLines | LevelTraceFlags.AddThings, AimTraverse);
        return aim.TargetSlot >= 0 ? aim.Slopes.Z : 0;
    }

    /// <summary>
    /// Fires a hitscan trace dealing <paramref name="hitDamage"/> and invoking <paramref name="onShootSpecial"/> (<c>P_LineAttack</c>).
    /// </summary>
    public void LineAttack(
        EntMutIdx shooter,
        uint angle,
        int distance,
        int slope,
        int hitDamage,
        Action<EntMutIdx, int>? onShootSpecial)
    {
        var start = (shooter.Position.X, shooter.Position.Y);
        var end = (
            start.X + (distance >> Fixed16.FracBits) * DoomTables.Cos(angle),
            start.Y + (distance >> Fixed16.FracBits) * DoomTables.Sin(angle));

        aim = new()
        {
            Shooter = shooter,
            Range = distance,
            ShootZ = shooter.Position.Z + (shooter.Height >> 1) + 8 * Fixed16.FracUnit,
            Slopes = (0, 0, slope),
            Damage = hitDamage,
            TargetSlot = aim.TargetSlot,
            OnShootSpecial = onShootSpecial,
        };
        geom.PathTraverse(start, end, LevelTraceFlags.AddLines | LevelTraceFlags.AddThings, ShootTraverse);
    }

    private bool AimTraverse(LevelIntercept hit) => hit.IsLine ? AimLine(hit) : AimThing(hit);

    private bool AimLine(LevelIntercept hit)
    {
        ref readonly var line = ref map.Linedefs[hit.Index];

        if ((line.Flags & DoomLineFlags.TwoSided) == 0)
            return false;

        var open = geom.LineOpening(hit.Index);

        if (open.OpenBottom >= open.OpenTop)
            return false;

        var dist = Fixed16.Mul(aim.Range, hit.Frac);
        var front = map.Sectors[line.Sides.FrontSector].Metrics;
        var back = map.Sectors[line.Sides.BackSector].Metrics;

        if (front.FloorHeight != back.FloorHeight)
        {
            var slope = Fixed16.Div(open.OpenBottom - aim.ShootZ, dist);

            if (slope > aim.Slopes.Y)
                aim.Slopes = (aim.Slopes.X, slope, aim.Slopes.Z);
        }

        if (front.CeilingHeight != back.CeilingHeight)
        {
            var slope = Fixed16.Div(open.OpenTop - aim.ShootZ, dist);

            if (slope < aim.Slopes.X)
                aim.Slopes = (slope, aim.Slopes.Y, aim.Slopes.Z);
        }

        return aim.Slopes.X > aim.Slopes.Y;
    }

    private bool AimThing(LevelIntercept hit)
    {
        if (!thinkers.TryGet(hit.Index, out var th) || th.Slot == aim.Shooter.Slot)
            return true;

        if ((th.Flags & DoomMobjFlags.Shootable) == 0)
            return true;

        var d = Fixed16.Mul(aim.Range, hit.Frac);
        var top = Fixed16.Div(th.Position.Z + th.Height - aim.ShootZ, d);

        if (top < aim.Slopes.Y)
            return true;

        var bot = Fixed16.Div(th.Position.Z - aim.ShootZ, d);

        if (bot > aim.Slopes.X)
            return true;

        top = Math.Min(top, aim.Slopes.X);
        bot = Math.Max(bot, aim.Slopes.Y);
        aim.Slopes = (aim.Slopes.X, aim.Slopes.Y, (top + bot) / 2);
        aim.TargetSlot = th.Slot;
        return false;
    }

    private bool ShootTraverse(LevelIntercept hit) => hit.IsLine ? ShootLine(hit) : ShootThing(hit);

    private bool ShootLine(LevelIntercept hit)
    {
        ref readonly var line = ref map.Linedefs[hit.Index];

        if (line.Special != 0)
            aim.OnShootSpecial?.Invoke(aim.Shooter, hit.Index);

        if ((line.Flags & DoomLineFlags.TwoSided) != 0 && !IsTwoSidedLineBlocked(in line, hit))
            return true;

        var frac = hit.Frac - Fixed16.Div(4 * Fixed16.FracUnit, aim.Range);
        var hitX = geom.TraceOrigin.X + Fixed16.Mul(geom.TraceDelta.X, frac);
        var hitY = geom.TraceOrigin.Y + Fixed16.Mul(geom.TraceDelta.Y, frac);
        var hitZ = aim.ShootZ + Fixed16.Mul(aim.Slopes.Z, Fixed16.Mul(frac, aim.Range));
        var front = map.Sectors[line.Sides.FrontSector].Metrics;

        if (front.CeilingPic == map.SkyFlatIndex)
        {
            if (hitZ > front.CeilingHeight)
                return false;

            if (line.Sides.BackSector >= 0 && map.Sectors[line.Sides.BackSector].Metrics.CeilingPic == map.SkyFlatIndex)
                return false;
        }

        damage.SpawnPuff((hitX, hitY, hitZ), aim.Range);
        return false;
    }

    private bool IsTwoSidedLineBlocked(in LevelLinedef line, LevelIntercept hit)
    {
        var open = geom.LineOpening(hit.Index);
        var dist = Fixed16.Mul(aim.Range, hit.Frac);
        var front = map.Sectors[line.Sides.FrontSector].Metrics;
        var back = map.Sectors[line.Sides.BackSector].Metrics;

        if (front.FloorHeight != back.FloorHeight && Fixed16.Div(open.OpenBottom - aim.ShootZ, dist) > aim.Slopes.Z)
            return true;

        return front.CeilingHeight != back.CeilingHeight && Fixed16.Div(open.OpenTop - aim.ShootZ, dist) < aim.Slopes.Z;
    }

    private bool ShootThing(LevelIntercept hit)
    {
        if (!thinkers.TryGet(hit.Index, out var th) || th.Slot == aim.Shooter.Slot)
            return true;

        if ((th.Flags & DoomMobjFlags.Shootable) == 0)
            return true;

        var d = Fixed16.Mul(aim.Range, hit.Frac);
        var top = Fixed16.Div(th.Position.Z + th.Height - aim.ShootZ, d);
        var bot = Fixed16.Div(th.Position.Z - aim.ShootZ, d);

        if (top < aim.Slopes.Z || bot > aim.Slopes.Z)
            return true;

        var impactFrac = hit.Frac - Fixed16.Div(10 * Fixed16.FracUnit, aim.Range);
        var px = geom.TraceOrigin.X + Fixed16.Mul(geom.TraceDelta.X, impactFrac);
        var py = geom.TraceOrigin.Y + Fixed16.Mul(geom.TraceDelta.Y, impactFrac);
        var pz = aim.ShootZ + Fixed16.Mul(aim.Slopes.Z, Fixed16.Mul(impactFrac, aim.Range));

        if ((th.Flags & DoomMobjFlags.NoBlood) != 0)
            damage.SpawnPuff((px, py, pz), aim.Range);
        else damage.SpawnBlood((px, py, pz), aim.Damage);

        if (aim.Damage > 0)
            damage.DamageMobj(th, aim.Shooter.Slot, aim.Shooter.Slot, aim.Damage);

        return false;
    }

    private struct AimState
    {
        public EntMutIdx Shooter;
        public int Range;
        public int ShootZ;
        public Vec3i Slopes;
        public int Damage;
        public int TargetSlot;
        public Action<EntMutIdx, int>? OnShootSpecial;
    }
}

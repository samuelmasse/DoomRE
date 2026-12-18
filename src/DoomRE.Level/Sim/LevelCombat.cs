namespace DoomRE;

/// <summary>Hitscan coordination, splash damage, missiles, and sound flooding (<c>p_map/mobj/enemy.c</c>).</summary>
[Level]
public class LevelCombat(
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelThingLinks links,
    LevelMobjSpawner spawner,
    LevelGeomQueries geom,
    LevelCollision collision,
    LevelDamage damage,
    LevelEvents events,
    LevelHitscan hitscan)
{
    public const int MeleeRange = 64 * Fixed16.FracUnit;
    public const int MissileRange = 32 * 64 * Fixed16.FracUnit;

    /// <summary>Gets the last auto-aim target Ent slot from <see cref="AimLineAttack"/>, or -1.</summary>
    public int LastAimTargetSlot => hitscan.LastAimTargetSlot;

    /// <summary>
    /// Auto-aims along <paramref name="angle"/> up to <paramref name="distance"/>, returning vertical slope (<c>P_AimLineAttack</c>).
    /// </summary>
    public int AimLineAttack(EntMutIdx shooter, uint angle, int distance) =>
        hitscan.AimLineAttack(shooter, angle, distance);

    /// <summary>
    /// Fires a hitscan trace dealing <paramref name="hitDamage"/> and invoking <paramref name="onShootSpecial"/> (<c>P_LineAttack</c>).
    /// </summary>
    public void LineAttack(
        EntMutIdx shooter,
        uint angle,
        int distance,
        int slope,
        int hitDamage,
        Action<EntMutIdx, int>? onShootSpecial) =>
        hitscan.LineAttack(shooter, angle, distance, slope, hitDamage, onShootSpecial);

    /// <summary>Applies Chebyshev splash damage centered at <paramref name="spot"/> (<c>P_RadiusAttack</c>).</summary>
    public void RadiusAttack(EntMutIdx spot, int sourceSlot, int splashDamage)
    {
        // Vanilla p_map.c computes (damage + MAXRADIUS) << FRACBITS; MAXRADIUS is already shifted, so it overflows to damage << FRACBITS.
        var dist = Fixed16.FromInt(splashDamage);
        var pos = spot.Position;
        var org = map.BlockmapOrigin;
        var grid = map.Blockmap.GridSize;
        var xl = Math.Max(0, (pos.X - dist - org.X) >> LevelMap.MapBlockShift);
        var xh = Math.Min(grid.X - 1, (pos.X + dist - org.X) >> LevelMap.MapBlockShift);
        var yl = Math.Max(0, (pos.Y - dist - org.Y) >> LevelMap.MapBlockShift);
        var yh = Math.Min(grid.Y - 1, (pos.Y + dist - org.Y) >> LevelMap.MapBlockShift);

        for (var by = yl; by <= yh; by++)
        {
            for (var bx = xl; bx <= xh; bx++)
                ApplySplashToBlock(bx, by, spot, sourceSlot, splashDamage);
        }
    }

    /// <summary>Spawns a monster projectile aimed toward <paramref name="dest"/> (<c>P_SpawnMissile</c>).</summary>
    public EntMutIdx SpawnMissile(EntMutIdx source, EntMutIdx dest, DoomMobjType type)
    {
        var startPos = new Vec3i(source.Position.X, source.Position.Y, source.Position.Z + 32 * Fixed16.FracUnit);
        var th = spawner.SpawnMobj(startPos, type);
        var info = DoomInfoCatalog.GetMobjInfo(type);
        events.EmitSound(th.Slot, (startPos.X, startPos.Y), info.SeeSound);

        th.TargetSlot = source.Slot;
        var delta = (dest.Position.X - source.Position.X, dest.Position.Y - source.Position.Y);
        var an = DoomTables.PointToAngle(delta);

        if ((dest.Flags & DoomMobjFlags.Shadow) != 0)
            an += (uint)(random.PSubRandom() << 20);

        th.Angle = an;
        var momX = Fixed16.Mul(info.Speed, DoomTables.Cos(an));
        var momY = Fixed16.Mul(info.Speed, DoomTables.Sin(an));
        var dist = Math.Max(1, Fixed16.ApproxDistance(delta) / Math.Max(1, info.Speed));
        var momZ = (dest.Position.Z - source.Position.Z) / dist;
        th.Momentum = (momX, momY, momZ);
        CheckMissileSpawn(th);
        return th;
    }

    /// <summary>Spawns a player rocket, plasma bolt, or BFG ball with 3-angle auto-aim (<c>P_SpawnPlayerMissile</c>).</summary>
    public EntMutIdx SpawnPlayerMissile(EntMutIdx source, DoomMobjType type)
    {
        var an = source.Angle;
        var slope = AimLineAttack(source, an, 16 * 64 * Fixed16.FracUnit);

        if (LastAimTargetSlot < 0)
        {
            an += 1u << 26;
            slope = AimLineAttack(source, an, 16 * 64 * Fixed16.FracUnit);

            if (LastAimTargetSlot < 0)
            {
                an -= 2u << 26;
                slope = AimLineAttack(source, an, 16 * 64 * Fixed16.FracUnit);
            }

            if (LastAimTargetSlot < 0)
            {
                an = source.Angle;
                slope = 0;
            }
        }

        var pos = new Vec3i(source.Position.X, source.Position.Y, source.Position.Z + 32 * Fixed16.FracUnit);
        var th = spawner.SpawnMobj(pos, type);
        var info = DoomInfoCatalog.GetMobjInfo(type);
        events.EmitSound(th.Slot, (pos.X, pos.Y), info.SeeSound);

        th.TargetSlot = source.Slot;
        th.Angle = an;
        th.Momentum = (
            Fixed16.Mul(info.Speed, DoomTables.Cos(an)),
            Fixed16.Mul(info.Speed, DoomTables.Sin(an)),
            Fixed16.Mul(info.Speed, slope));
        CheckMissileSpawn(th);
        return th;
    }

    /// <summary>
    /// Propagates player gunfire noise across connected sectors, stopping after two sound-block lines (<c>P_NoiseAlert</c>).
    /// </summary>
    public void NoiseAlert(EntMutIdx target, EntMutIdx emitter)
    {
        map.ValidCount++;
        RecursiveSound(map.Sectors[emitter.Sector], 0, target.Slot);
    }

    private void ApplySplashToBlock(int bx, int by, EntMutIdx spot, int sourceSlot, int splashDamage)
    {
        var pos = spot.Position;
        var list = links.GetBlockThings(bx, by);

        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (i >= list.Count || !thinkers.TryGet(list[i], out var thing))
                continue;

            if ((thing.Flags & DoomMobjFlags.Shootable) == 0)
                continue;

            if (thing.MobjType is DoomMobjType.MT_CYBORG or DoomMobjType.MT_SPIDER)
                continue;

            var dx = Math.Abs(thing.Position.X - pos.X);
            var dy = Math.Abs(thing.Position.Y - pos.Y);
            var d = Math.Max(0, (Math.Max(dx, dy) - thing.Radius) >> Fixed16.FracBits);

            if (d < splashDamage && geom.CheckSight(thing, spot))
                damage.DamageMobj(thing, spot.Slot, sourceSlot, splashDamage - d);
        }
    }

    private void RecursiveSound(LevelSector sector, int soundBlocks, int targetSlot)
    {
        if (sector.Metrics.ValidCount == map.ValidCount && sector.Audio.SoundTraversed <= soundBlocks + 1)
            return;

        sector.Metrics.ValidCount = map.ValidCount;
        sector.Audio.SoundTraversed = soundBlocks + 1;
        sector.Audio.SoundTargetSlot = targetSlot;

        foreach (var lineIdx in sector.Lines)
        {
            ref readonly var line = ref map.Linedefs[lineIdx];

            if ((line.Flags & DoomLineFlags.TwoSided) == 0 || line.Sides.BackSector < 0)
                continue;

            if (geom.LineOpening(lineIdx).OpenRange <= 0)
                continue;

            var otherIdx = line.Sides.FrontSector == sector.Index ? line.Sides.BackSector : line.Sides.FrontSector;
            var other = map.Sectors[otherIdx];

            if ((line.Flags & DoomLineFlags.SoundBlock) != 0)
            {
                if (soundBlocks == 0)
                    RecursiveSound(other, 1, targetSlot);
            }
            else RecursiveSound(other, soundBlocks, targetSlot);
        }
    }

    private void CheckMissileSpawn(EntMutIdx th)
    {
        th.Tics = Math.Max(1, th.Tics - (random.PRandom() & 3));
        var nextX = th.Position.X + (th.Momentum.X >> 1);
        var nextY = th.Position.Y + (th.Momentum.Y >> 1);
        var nextZ = th.Position.Z + (th.Momentum.Z >> 1);
        th.Position = (nextX, nextY, nextZ);

        if (!collision.TryMove(th, (nextX, nextY), null))
            damage.ExplodeMissile(th);
    }
}

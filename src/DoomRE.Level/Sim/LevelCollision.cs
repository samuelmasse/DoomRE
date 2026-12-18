namespace DoomRE;

/// <summary>2D AABB collision checks, movement stepping, and teleport stomping (<c>p_map.c</c>).</summary>
[Level]
public class LevelCollision(
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelThingLinks links,
    LevelStateRunner stateRunner,
    LevelGeomQueries geom,
    LevelDamage damage,
    LevelInteraction interaction)
{
    public const int MaxRadius = 32 * Fixed16.FracUnit;
    private const int StepHeight = 24 * Fixed16.FracUnit;

    private readonly List<int> specHits = [];
    private MoveCheckState check;

    /// <summary>Gets whether the last <see cref="TryMove"/> failed solely due to Z opening height (for flying monsters).</summary>
    public bool FloatOk => check.FloatOk;
    /// <summary>Gets the blocking ceiling linedef index from the last <see cref="CheckPosition"/>, or -1.</summary>
    public int CeilingLine => check.CeilingLine;
    /// <summary>Gets the target floor height computed by the last <see cref="CheckPosition"/> (<c>tmfloorz</c>).</summary>
    public int CheckFloorZ => check.FloorZ;
    /// <summary>Gets the target ceiling height computed by the last <see cref="CheckPosition"/> (<c>tmceilingz</c>).</summary>
    public int CheckCeilingZ => check.CeilingZ;
    /// <summary>Gets the special linedefs touched during the last <see cref="CheckPosition"/> (<c>spechit</c>).</summary>
    public List<int> SpecHits => specHits;

    /// <summary>Tests whether <paramref name="thing"/> can occupy <paramref name="target"/> without solid overlaps.</summary>
    public bool CheckPosition(EntMutIdx thing, Vec2i target)
    {
        var r = thing.Radius;
        var box = new Box2i((target.X - r, target.Y - r), (target.X + r, target.Y + r));
        var ss = map.PointInSubsector(target);
        var sec = map.Sectors[map.Subsectors[ss].Sector].Metrics;

        check = new()
        {
            Target = target,
            Box = box,
            FloorZ = sec.FloorHeight,
            DropoffZ = sec.FloorHeight,
            CeilingZ = sec.CeilingHeight,
            CeilingLine = -1,
        };
        map.ValidCount++;
        specHits.Clear();

        if ((thing.Flags & DoomMobjFlags.NoClip) != 0)
            return true;

        map.ValidCount++;
        specHits.Clear();
        return CheckBlockRange(box, MaxRadius, thing, CheckBlockThings)
            && CheckBlockRange(box, 0, thing, CheckBlockLines);
    }

    /// <summary>
    /// Attempts to move <paramref name="thing"/> to <paramref name="target"/>, invoking <paramref name="onCrossSpecial"/> on crossed lines.
    /// </summary>
    public bool TryMove(EntMutIdx thing, Vec2i target, Action<int, int, EntMutIdx>? onCrossSpecial)
    {
        check.FloatOk = false;

        if (!CheckPosition(thing, target))
            return false;

        if ((thing.Flags & DoomMobjFlags.NoClip) == 0 && !CheckVerticalClearance(thing))
            return false;

        var oldPos = (thing.Position.X, thing.Position.Y);
        links.UnsetThingPosition(thing);
        thing.FloorZ = check.FloorZ;
        thing.CeilingZ = check.CeilingZ;
        thing.Position = (target.X, target.Y, thing.Position.Z);
        links.SetThingPosition(thing);

        if ((thing.Flags & (DoomMobjFlags.Teleport | DoomMobjFlags.NoClip)) == 0 && onCrossSpecial != null)
            TriggerCrossedSpecials(thing, oldPos, onCrossSpecial);

        return true;
    }

    /// <summary>Teleports <paramref name="thing"/> to <paramref name="target"/> (<c>P_TeleportMove</c>).</summary>
    public bool TeleportMove(EntMutIdx thing, Vec2i target)
    {
        var r = thing.Radius;
        var box = new Box2i((target.X - r, target.Y - r), (target.X + r, target.Y + r));
        var ss = map.PointInSubsector(target);
        var sec = map.Sectors[map.Subsectors[ss].Sector].Metrics;
        map.ValidCount++;
        specHits.Clear();
        check.Target = target;

        if (!CheckBlockRange(box, MaxRadius, thing, StompBlockThings))
            return false;

        links.UnsetThingPosition(thing);
        thing.FloorZ = sec.FloorHeight;
        thing.CeilingZ = sec.CeilingHeight;
        thing.Position = (target.X, target.Y, thing.Position.Z);
        links.SetThingPosition(thing);
        return true;
    }

    private bool CheckVerticalClearance(EntMutIdx thing)
    {
        if (check.CeilingZ - check.FloorZ < thing.Height)
            return false;

        check.FloatOk = true;

        if ((thing.Flags & DoomMobjFlags.Teleport) == 0 && check.CeilingZ - thing.Position.Z < thing.Height)
            return false;

        if ((thing.Flags & DoomMobjFlags.Teleport) == 0 && check.FloorZ - thing.Position.Z > StepHeight)
            return false;

        return (thing.Flags & (DoomMobjFlags.Dropoff | DoomMobjFlags.Float)) != 0
            || check.FloorZ - check.DropoffZ <= StepHeight;
    }

    private void TriggerCrossedSpecials(EntMutIdx thing, Vec2i oldPos, Action<int, int, EntMutIdx> onCrossSpecial)
    {
        while (specHits.Count > 0)
        {
            var lineIdx = specHits[^1];
            specHits.RemoveAt(specHits.Count - 1);
            ref readonly var line = ref map.Linedefs[lineIdx];
            var v1 = map.Vertexes[line.Geo.V1];
            var side = Fixed16.PointOnSide((thing.Position.X, thing.Position.Y), v1, line.Geo.Delta);
            var oldSide = Fixed16.PointOnSide(oldPos, v1, line.Geo.Delta);

            if (side != oldSide && line.Special != 0)
                onCrossSpecial(lineIdx, oldSide, thing);
        }
    }

    private bool CheckBlockRange(Box2i box, int pad, EntMutIdx thing, Func<int, int, EntMutIdx, bool> visitor)
    {
        var org = map.BlockmapOrigin;
        var grid = map.Blockmap.GridSize;
        var xl = Math.Clamp((box.Min.X - org.X - pad) >> LevelMap.MapBlockShift, 0, grid.X - 1);
        var xh = Math.Clamp((box.Max.X - org.X + pad) >> LevelMap.MapBlockShift, 0, grid.X - 1);
        var yl = Math.Clamp((box.Min.Y - org.Y - pad) >> LevelMap.MapBlockShift, 0, grid.Y - 1);
        var yh = Math.Clamp((box.Max.Y - org.Y + pad) >> LevelMap.MapBlockShift, 0, grid.Y - 1);

        for (var bx = xl; bx <= xh; bx++)
        {
            for (var by = yl; by <= yh; by++)
            {
                if (!visitor(bx, by, thing))
                    return false;
            }
        }

        return true;
    }

    private bool StompBlockThings(int bx, int by, EntMutIdx thing)
    {
        var list = links.GetBlockThings(bx, by);

        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (!thinkers.TryGet(list[i], out var other) || other.Slot == thing.Slot)
                continue;

            if ((other.Flags & DoomMobjFlags.Shootable) == 0)
                continue;

            var blockDist = other.Radius + thing.Radius;

            if (Math.Abs(other.Position.X - check.Target.X) >= blockDist
                || Math.Abs(other.Position.Y - check.Target.Y) >= blockDist)
                continue;

            if (thing.PlayerIndex < 0 && session.State.Map != 30)
                return false;

            damage.DamageMobj(other, thing.Slot, thing.Slot, 10000);
        }

        return true;
    }

    private bool CheckBlockThings(int bx, int by, EntMutIdx mover)
    {
        var list = links.GetBlockThings(bx, by);

        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (!thinkers.TryGet(list[i], out var other) || other.Slot == mover.Slot)
                continue;

            if ((other.Flags & (DoomMobjFlags.Solid | DoomMobjFlags.Special | DoomMobjFlags.Shootable)) == 0)
                continue;

            var blockDist = other.Radius + mover.Radius;

            if (Math.Abs(other.Position.X - check.Target.X) >= blockDist
                || Math.Abs(other.Position.Y - check.Target.Y) >= blockDist)
                continue;

            if (!ResolveThingOverlap(mover, other))
                return false;
        }

        return true;
    }

    private bool ResolveThingOverlap(EntMutIdx mover, EntMutIdx other)
    {
        if ((mover.Flags & DoomMobjFlags.SkullFly) != 0)
        {
            var dmg = ((random.PRandom() % 8) + 1) * DoomInfoCatalog.GetMobjInfo(mover.MobjType).Damage;
            damage.DamageMobj(other, mover.Slot, mover.Slot, dmg);
            mover.Flags &= ~DoomMobjFlags.SkullFly;
            mover.Momentum = Vec3i.Zero;
            stateRunner.SetMobjState(mover, DoomInfoCatalog.GetMobjInfo(mover.MobjType).SpawnState);
            return false;
        }

        if ((mover.Flags & DoomMobjFlags.Missile) != 0)
            return ResolveMissileOverlap(mover, other);

        if ((other.Flags & DoomMobjFlags.Special) != 0)
        {
            var solid = (other.Flags & DoomMobjFlags.Solid) != 0;

            if ((mover.Flags & DoomMobjFlags.Pickup) != 0)
                interaction.TouchSpecialThing(other, mover);

            return !solid;
        }

        return (other.Flags & DoomMobjFlags.Solid) == 0;
    }

    private bool ResolveMissileOverlap(EntMutIdx mover, EntMutIdx other)
    {
        if (mover.Position.Z > other.Position.Z + other.Height
            || mover.Position.Z + mover.Height < other.Position.Z)
            return true;

        if (mover.TargetSlot >= 0 && thinkers.TryGet(mover.TargetSlot, out var owner))
        {
            if (owner.Slot == other.Slot)
                return true;

            if (owner.MobjType == other.MobjType
                || (owner.MobjType == DoomMobjType.MT_KNIGHT && other.MobjType == DoomMobjType.MT_BRUISER)
                || (owner.MobjType == DoomMobjType.MT_BRUISER && other.MobjType == DoomMobjType.MT_KNIGHT))
            {
                if (other.MobjType != DoomMobjType.MT_PLAYER)
                    return false;
            }
        }

        if ((other.Flags & DoomMobjFlags.Shootable) == 0)
            return (other.Flags & DoomMobjFlags.Solid) == 0;

        var dmg = ((random.PRandom() % 8) + 1) * DoomInfoCatalog.GetMobjInfo(mover.MobjType).Damage;
        damage.DamageMobj(other, mover.Slot, mover.TargetSlot, dmg);
        return false;
    }

    private bool CheckBlockLines(int bx, int by, EntMutIdx mover)
    {
        var vc = map.ValidCount;

        foreach (var lineIdx in map.Blockmap.GetCellLines(bx, by))
        {
            ref var line = ref map.Linedefs[lineIdx];

            if (line.ValidCount == vc)
                continue;

            line.ValidCount = vc;

            if (!CheckLineAgainstBox(lineIdx, in line, mover))
                return false;
        }

        return true;
    }

    private bool CheckLineAgainstBox(int lineIdx, in LevelLinedef line, EntMutIdx mover)
    {
        if (check.Box.Max.X <= line.Geo.BoundingBox.Min.X
            || check.Box.Min.X >= line.Geo.BoundingBox.Max.X
            || check.Box.Max.Y <= line.Geo.BoundingBox.Min.Y
            || check.Box.Min.Y >= line.Geo.BoundingBox.Max.Y)
            return true;

        if (geom.BoxOnLineSide(check.Box, in line) != -1)
            return true;

        if (line.Sides.BackSector < 0)
            return false;

        if ((mover.Flags & DoomMobjFlags.Missile) == 0)
        {
            if ((line.Flags & DoomLineFlags.Blocking) != 0)
                return false;

            if (mover.PlayerIndex < 0 && (line.Flags & DoomLineFlags.BlockMonsters) != 0)
                return false;
        }

        var open = geom.LineOpening(lineIdx);

        if (open.OpenTop < check.CeilingZ)
        {
            check.CeilingZ = open.OpenTop;
            check.CeilingLine = lineIdx;
        }

        if (open.OpenBottom > check.FloorZ)
            check.FloorZ = open.OpenBottom;

        if (open.LowFloor < check.DropoffZ)
            check.DropoffZ = open.LowFloor;

        if (line.Special != 0)
            specHits.Add(lineIdx);

        return true;
    }

    private struct MoveCheckState
    {
        public Vec2i Target;
        public Box2i Box;
        public int FloorZ;
        public int DropoffZ;
        public int CeilingZ;
        public int CeilingLine;
        public bool FloatOk;
    }
}

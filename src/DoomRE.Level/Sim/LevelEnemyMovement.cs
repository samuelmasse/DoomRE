namespace DoomRE;

/// <summary>Monster pathfinding, stepping, range checks, and player vision scans (<c>p_enemy.c</c>).</summary>
[Level]
public class LevelEnemyMovement(
    WorldSession session,
    WorldRandom random,
    LevelThinkerOrder thinkers,
    LevelGeomQueries geom,
    LevelCollision collision,
    LevelSectorSpecials specials)
{
    public static readonly int[] XSpeed = [Fixed16.FracUnit, 47000, 0, -47000, -Fixed16.FracUnit, -47000, 0, 47000];
    public static readonly int[] YSpeed = [0, 47000, Fixed16.FracUnit, 47000, 0, -47000, -Fixed16.FracUnit, -47000];

    private const int FloatSpeed = 4 * Fixed16.FracUnit;
    private static readonly int[] OppositeDir = [4, 5, 6, 7, 0, 1, 2, 3, 8];
    private static readonly int[] DiagDirs = [3, 1, 5, 7];

    /// <summary>Checks melee attack distance and sight (<c>P_CheckMeleeRange</c>).</summary>
    public bool CheckMeleeRange(EntMutIdx actor, EntMutIdx target)
    {
        var dist = Fixed16.ApproxDistance((target.Position.X - actor.Position.X, target.Position.Y - actor.Position.Y));
        return dist < LevelCombat.MeleeRange - 20 * Fixed16.FracUnit + target.Radius && geom.CheckSight(actor, target);
    }

    /// <summary>Checks missile attack line-of-sight and distance probability (<c>P_CheckMissileRange</c>).</summary>
    public bool CheckMissileRange(EntMutIdx actor, EntMutIdx target)
    {
        if (!geom.CheckSight(actor, target))
            return false;

        if ((actor.Flags & DoomMobjFlags.JustHit) != 0)
        {
            actor.Flags &= ~DoomMobjFlags.JustHit;
            return true;
        }

        if (actor.ReactionTime > 0)
            return false;

        var delta = (actor.Position.X - target.Position.X, actor.Position.Y - target.Position.Y);
        var dist = (Fixed16.ApproxDistance(delta) >> Fixed16.FracBits) - 64;

        if (DoomInfoCatalog.GetMobjInfo(actor.MobjType).MeleeState == DoomStateId.S_NULL)
            dist -= 128;

        if (actor.MobjType == DoomMobjType.MT_VILE && dist > 14 * 64)
            return false;

        if (actor.MobjType == DoomMobjType.MT_UNDEAD)
        {
            if (dist < 196)
                return false;

            dist >>= 1;
        }

        if (actor.MobjType is DoomMobjType.MT_CYBORG or DoomMobjType.MT_SPIDER or DoomMobjType.MT_SKULL)
            dist >>= 1;

        if (dist > 200)
            dist = 200;

        if (actor.MobjType == DoomMobjType.MT_CYBORG && dist > 160)
            dist = 160;

        return random.PRandom() >= dist;
    }

    /// <summary>Tries one monster step in its current <see cref="ILevelComponents.MoveDir"/> (<c>P_Move</c>).</summary>
    public bool Move(EntMutIdx actor)
    {
        if (actor.MoveDir == 8)
            return false;

        var speed = DoomInfoCatalog.GetMobjInfo(actor.MobjType).Speed;

        if (session.State.Rules.FastMonsters && actor.MobjType == DoomMobjType.MT_SERGEANT)
            speed *= 2;

        var tryPos = new Vec2i(
            actor.Position.X + speed * XSpeed[actor.MoveDir],
            actor.Position.Y + speed * YSpeed[actor.MoveDir]);

        if (!collision.TryMove(actor, tryPos, specials.CrossSpecialLine))
            return HandleBlockedMove(actor);

        actor.Flags &= ~DoomMobjFlags.InFloat;

        if ((actor.Flags & DoomMobjFlags.Float) == 0)
            actor.Position = (actor.Position.X, actor.Position.Y, actor.FloorZ);

        return true;
    }

    /// <summary>Scans active players for a visible target (<c>P_LookForPlayers</c>).</summary>
    public bool LookForPlayers(EntMutIdx actor, bool allAround)
    {
        var c = 0;
        var stop = (actor.LastLook - 1) & 3;

        for (; ; actor.LastLook = (actor.LastLook + 1) & 3)
        {
            if (!session.PlayersInGame[actor.LastLook])
                continue;

            if (c++ == 2 || actor.LastLook == stop)
                return false;

            var player = session.Players[actor.LastLook];

            if (player.Data.Combat.Health <= 0 || !thinkers.TryGet(player.Data.MobjSlot, out var pMo))
                continue;

            if (!geom.CheckSight(actor, pMo))
                continue;

            if (!allAround && !IsInFrontOrClose(actor, pMo))
                continue;

            actor.TargetSlot = pMo.Slot;
            return true;
        }
    }

    /// <summary>Chooses a new chase direction toward <paramref name="target"/> (<c>P_NewChaseDir</c>).</summary>
    public void NewChaseDir(EntMutIdx actor, EntMutIdx target)
    {
        var oldDir = actor.MoveDir;
        var turnaround = OppositeDir[oldDir];
        var dx = target.Position.X - actor.Position.X;
        var dy = target.Position.Y - actor.Position.Y;

        var d1 = dx > 10 * Fixed16.FracUnit ? 0 : dx < -10 * Fixed16.FracUnit ? 4 : 8;
        var d2 = dy < -10 * Fixed16.FracUnit ? 6 : dy > 10 * Fixed16.FracUnit ? 2 : 8;

        if (d1 != 8 && d2 != 8)
        {
            actor.MoveDir = DiagDirs[((dy < 0 ? 1 : 0) << 1) + (dx > 0 ? 1 : 0)];

            if (actor.MoveDir != turnaround && TryWalk(actor))
                return;
        }

        if (random.PRandom() > 200 || Math.Abs(dy) > Math.Abs(dx))
            (d1, d2) = (d2, d1);

        if (d1 == turnaround)
            d1 = 8;

        if (d2 == turnaround)
            d2 = 8;

        if (d1 != 8 && TrySetWalk(actor, d1))
            return;

        if (d2 != 8 && TrySetWalk(actor, d2))
            return;

        if (oldDir != 8 && TrySetWalk(actor, oldDir))
            return;

        TryFallbackChaseDir(actor, turnaround);
    }

    /// <summary>Turns <paramref name="actor"/> by 45 degrees toward its active <see cref="ILevelComponents.MoveDir"/>.</summary>
    public static void TurnTowardMoveDir(EntMutIdx actor)
    {
        actor.Angle &= 7u << 29;
        var delta = (int)(actor.Angle - ((uint)actor.MoveDir << 29));

        if (delta > 0)
            actor.Angle -= BamAngle.Ang45;
        else if (delta < 0)
            actor.Angle += BamAngle.Ang45;
    }

    private bool HandleBlockedMove(EntMutIdx actor)
    {
        if ((actor.Flags & DoomMobjFlags.Float) != 0 && collision.FloatOk)
        {
            var z = actor.Position.Z + (actor.Position.Z < collision.CheckFloorZ ? FloatSpeed : -FloatSpeed);
            actor.Position = (actor.Position.X, actor.Position.Y, z);
            actor.Flags |= DoomMobjFlags.InFloat;
            return true;
        }

        if (collision.SpecHits.Count == 0)
            return false;

        actor.MoveDir = 8;
        var good = false;

        while (collision.SpecHits.Count > 0)
        {
            var lineIdx = collision.SpecHits[^1];
            collision.SpecHits.RemoveAt(collision.SpecHits.Count - 1);

            if (specials.UseSpecialLine(actor, lineIdx, 0))
                good = true;
        }

        return good;
    }

    private static bool IsInFrontOrClose(EntMutIdx actor, EntMutIdx pMo)
    {
        var delta = (pMo.Position.X - actor.Position.X, pMo.Position.Y - actor.Position.Y);
        var an = DoomTables.PointToAngle(delta) - actor.Angle;
        return an <= BamAngle.Ang90 || an >= BamAngle.Ang270 || Fixed16.ApproxDistance(delta) <= LevelCombat.MeleeRange;
    }

    private void TryFallbackChaseDir(EntMutIdx actor, int turnaround)
    {
        if ((random.PRandom() & 1) != 0)
        {
            for (var dir = 0; dir <= 7; dir++)
            {
                if (dir != turnaround && TrySetWalk(actor, dir))
                    return;
            }
        }
        else
        {
            for (var dir = 7; dir >= 0; dir--)
            {
                if (dir != turnaround && TrySetWalk(actor, dir))
                    return;
            }
        }

        if (turnaround != 8 && TrySetWalk(actor, turnaround))
            return;

        actor.MoveDir = 8;
    }

    private bool TrySetWalk(EntMutIdx actor, int dir)
    {
        actor.MoveDir = dir;
        return TryWalk(actor);
    }

    private bool TryWalk(EntMutIdx actor)
    {
        if (!Move(actor))
            return false;

        actor.MoveCount = random.PRandom() & 15;
        return true;
    }
}

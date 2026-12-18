namespace DoomRE;

/// <summary>Core monster sight, chasing, and classic attack actions (<c>p_enemy.c</c>).</summary>
[Level]
public class LevelEnemyAi(
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelStateRunner stateRunner,
    LevelGeomQueries geom,
    LevelCombat combat,
    LevelDamage damage,
    LevelSectorSpecials specials,
    LevelEnemyMovement movement,
    LevelEvents events)
{
    private const int SkullSpeed = 20 * Fixed16.FracUnit;

    /// <summary>Scans for players via sector sound target or 180-degree vision (<c>A_Look</c>).</summary>
    public void Look(EntMutIdx actor)
    {
        actor.Threshold = 0;
        var soundTarget = map.Sectors[actor.Sector].Audio.SoundTargetSlot;
        var seeYou = false;

        if (soundTarget >= 0 && thinkers.TryGet(soundTarget, out var targ)
            && (targ.Flags & DoomMobjFlags.Shootable) != 0)
        {
            actor.TargetSlot = soundTarget;

            if ((actor.Flags & DoomMobjFlags.Ambush) != 0)
                seeYou = geom.CheckSight(actor, targ);
            else seeYou = true;
        }

        if (!seeYou && !movement.LookForPlayers(actor, false))
            return;

        var info = DoomInfoCatalog.GetMobjInfo(actor.MobjType);
        EmitSeeSound(actor, info.SeeSound);
        stateRunner.SetMobjState(actor, info.SeeState);
    }

    /// <summary>Advances monster movement, melee/missile decisions, and target reacquisition (<c>A_Chase</c>).</summary>
    public void Chase(EntMutIdx actor)
    {
        UpdateChaseTimers(actor);

        if (actor.MoveDir < 8)
            LevelEnemyMovement.TurnTowardMoveDir(actor);

        var info = DoomInfoCatalog.GetMobjInfo(actor.MobjType);

        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target)
            || (target.Flags & DoomMobjFlags.Shootable) == 0)
        {
            if (!movement.LookForPlayers(actor, true))
                stateRunner.SetMobjState(actor, info.SpawnState);

            return;
        }

        if (TryChaseAttack(actor, target, info))
            return;

        if (session.State.Rules.IsNetGame && actor.Threshold == 0 && !geom.CheckSight(actor, target)
            && movement.LookForPlayers(actor, true))
            return;

        if (--actor.MoveCount < 0 || !movement.Move(actor))
            movement.NewChaseDir(actor, target);

        if (info.ActiveSound != DoomSfxId.sfx_None && random.PRandom() < 3)
            events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), info.ActiveSound);
    }

    /// <summary>Faces <paramref name="actor"/> toward its active target (<c>A_FaceTarget</c>).</summary>
    public void FaceTarget(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target))
            return;

        actor.Flags &= ~DoomMobjFlags.Ambush;
        actor.Angle = DoomTables.PointToAngle((target.Position.X - actor.Position.X, target.Position.Y - actor.Position.Y));

        if ((target.Flags & DoomMobjFlags.Shadow) != 0)
            actor.Angle += (uint)(random.PSubRandom() << 21);
    }

    /// <summary>Zombieman hitscan shot (<c>A_PosAttack</c>).</summary>
    public void PosAttack(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0)
            return;

        FaceTarget(actor);
        var slope = combat.AimLineAttack(actor, actor.Angle, LevelCombat.MissileRange);
        events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_pistol);
        var angle = actor.Angle + (uint)(random.PSubRandom() << 20);
        combat.LineAttack(actor, angle, LevelCombat.MissileRange, slope, ((random.PRandom() % 5) + 1) * 3, specials.ShootSpecialLine);
    }

    /// <summary>Shotgun Guy 3-pellet burst (<c>A_SPosAttack</c>).</summary>
    public void SPosAttack(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0)
            return;

        events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_shotgn);
        FaceTarget(actor);
        var baseAng = actor.Angle;
        var slope = combat.AimLineAttack(actor, baseAng, LevelCombat.MissileRange);

        for (var i = 0; i < 3; i++)
        {
            var angle = baseAng + (uint)(random.PSubRandom() << 20);
            combat.LineAttack(actor, angle, LevelCombat.MissileRange, slope, ((random.PRandom() % 5) + 1) * 3, specials.ShootSpecialLine);
        }
    }

    /// <summary>Chaingunner / Spiderdemon rapid hitscan shot (<c>A_CPosAttack</c>).</summary>
    public void CPosAttack(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0)
            return;

        events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_shotgn);
        FaceTarget(actor);
        var slope = combat.AimLineAttack(actor, actor.Angle, LevelCombat.MissileRange);
        var angle = actor.Angle + (uint)(random.PSubRandom() << 20);
        combat.LineAttack(actor, angle, LevelCombat.MissileRange, slope, ((random.PRandom() % 5) + 1) * 3, specials.ShootSpecialLine);
    }

    /// <summary>Checks whether a Chaingunner or Spiderdemon should break fire (<c>A_CPosRefire</c>/<c>A_SpidRefire</c>).</summary>
    public void RefireCheck(EntMutIdx actor, int breakChance)
    {
        FaceTarget(actor);

        if (random.PRandom() < breakChance)
            return;

        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target)
            || target.Health <= 0 || !geom.CheckSight(actor, target))
            stateRunner.SetMobjState(actor, DoomInfoCatalog.GetMobjInfo(actor.MobjType).SeeState);
    }

    /// <summary>Imp melee scratch or fireball (<c>A_TroopAttack</c>).</summary>
    public void TroopAttack(EntMutIdx actor)
    {
        if (!TryGetTarget(actor, out var target))
            return;

        FaceTarget(actor);

        if (movement.CheckMeleeRange(actor, target))
        {
            events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_claw);
            damage.DamageMobj(target, actor.Slot, actor.Slot, ((random.PRandom() % 8) + 1) * 3);
            return;
        }

        combat.SpawnMissile(actor, target, DoomMobjType.MT_TROOPSHOT);
    }

    /// <summary>Demon / Spectre bite (<c>A_SargAttack</c>).</summary>
    public void SargAttack(EntMutIdx actor)
    {
        if (!TryGetTarget(actor, out var target))
            return;

        FaceTarget(actor);

        if (movement.CheckMeleeRange(actor, target))
            damage.DamageMobj(target, actor.Slot, actor.Slot, ((random.PRandom() % 10) + 1) * 4);
    }

    /// <summary>Cacodemon bite or lightning ball (<c>A_HeadAttack</c>).</summary>
    public void HeadAttack(EntMutIdx actor)
    {
        if (!TryGetTarget(actor, out var target))
            return;

        FaceTarget(actor);

        if (movement.CheckMeleeRange(actor, target))
        {
            damage.DamageMobj(target, actor.Slot, actor.Slot, ((random.PRandom() % 6) + 1) * 10);
            return;
        }

        combat.SpawnMissile(actor, target, DoomMobjType.MT_HEADSHOT);
    }

    /// <summary>Baron / Hell Knight melee or plasma ball (<c>A_BruisAttack</c>).</summary>
    public void BruisAttack(EntMutIdx actor)
    {
        if (!TryGetTarget(actor, out var target))
            return;

        if (movement.CheckMeleeRange(actor, target))
        {
            events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_claw);
            damage.DamageMobj(target, actor.Slot, actor.Slot, ((random.PRandom() % 8) + 1) * 10);
            return;
        }

        combat.SpawnMissile(actor, target, DoomMobjType.MT_BRUISERSHOT);
    }

    /// <summary>Lost Soul charging lunge (<c>A_SkullAttack</c>).</summary>
    public void SkullAttack(EntMutIdx actor)
    {
        if (!TryGetTarget(actor, out var target))
            return;

        actor.Flags |= DoomMobjFlags.SkullFly;
        var attackSfx = DoomInfoCatalog.GetMobjInfo(actor.MobjType).AttackSound;
        events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), attackSfx);
        FaceTarget(actor);
        var delta = (target.Position.X - actor.Position.X, target.Position.Y - actor.Position.Y);
        var dist = Math.Max(1, Fixed16.ApproxDistance(delta) / SkullSpeed);
        actor.Momentum = (
            Fixed16.Mul(SkullSpeed, DoomTables.Cos(actor.Angle)),
            Fixed16.Mul(SkullSpeed, DoomTables.Sin(actor.Angle)),
            (target.Position.Z + (target.Height >> 1) - actor.Position.Z) / dist);
    }

    /// <summary>Cyberdemon rocket or Arachnotron plasma launch.</summary>
    public void LaunchMissile(EntMutIdx actor, DoomMobjType missileType)
    {
        if (!TryGetTarget(actor, out var target))
            return;

        FaceTarget(actor);
        combat.SpawnMissile(actor, target, missileType);
    }

    /// <summary>Checks melee attack distance and sight (<c>P_CheckMeleeRange</c>).</summary>
    public bool CheckMeleeRange(EntMutIdx actor, EntMutIdx target) => movement.CheckMeleeRange(actor, target);

    /// <summary>Scans active players for a visible target (<c>P_LookForPlayers</c>).</summary>
    public bool LookForPlayers(EntMutIdx actor, bool allAround) => movement.LookForPlayers(actor, allAround);

    private void EmitSeeSound(EntMutIdx actor, DoomSfxId seeSound)
    {
        if (seeSound == DoomSfxId.sfx_None)
            return;

        var sfx = seeSound switch
        {
            DoomSfxId.sfx_posit1 or DoomSfxId.sfx_posit2 or DoomSfxId.sfx_posit3 =>
                DoomSfxId.sfx_posit1 + (random.PRandom() % 3),
            DoomSfxId.sfx_bgsit1 or DoomSfxId.sfx_bgsit2 =>
                DoomSfxId.sfx_bgsit1 + (random.PRandom() % 2),
            _ => seeSound,
        };

        if (actor.MobjType is DoomMobjType.MT_SPIDER or DoomMobjType.MT_CYBORG)
            events.EmitGlobalSound(sfx);
        else events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), sfx);
    }

    private void UpdateChaseTimers(EntMutIdx actor)
    {
        if (actor.ReactionTime > 0)
            actor.ReactionTime--;

        if (actor.Threshold > 0)
        {
            if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var curTarg) || curTarg.Health <= 0)
                actor.Threshold = 0;
            else actor.Threshold--;
        }
    }

    private bool TryChaseAttack(EntMutIdx actor, EntMutIdx target, in DoomMobjInfo info)
    {
        if ((actor.Flags & DoomMobjFlags.JustAttacked) != 0)
        {
            actor.Flags &= ~DoomMobjFlags.JustAttacked;

            if (session.State.Rules.Skill != DoomSkill.Nightmare && !session.State.Rules.FastMonsters)
                movement.NewChaseDir(actor, target);

            return true;
        }

        if (info.MeleeState != DoomStateId.S_NULL && movement.CheckMeleeRange(actor, target))
        {
            events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), info.AttackSound);
            stateRunner.SetMobjState(actor, info.MeleeState);
            return true;
        }

        var fast = session.State.Rules.Skill >= DoomSkill.Nightmare || session.State.Rules.FastMonsters;

        if (info.MissileState != DoomStateId.S_NULL && (fast || actor.MoveCount == 0)
            && movement.CheckMissileRange(actor, target))
        {
            stateRunner.SetMobjState(actor, info.MissileState);
            actor.Flags |= DoomMobjFlags.JustAttacked;
            return true;
        }

        return false;
    }

    private bool TryGetTarget(EntMutIdx actor, out EntMutIdx target)
    {
        if (actor.TargetSlot >= 0 && thinkers.TryGet(actor.TargetSlot, out target))
            return true;

        target = default;
        return false;
    }
}

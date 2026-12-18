namespace DoomRE;

/// <summary>Doom II special monsters: Arch-vile, Pain Elemental, Revenant, Mancubus, and boss triggers (<c>p_enemy.c</c>).</summary>
[Level]
public class LevelBossAi(
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelThingLinks links,
    LevelMobjSpawner spawner,
    LevelMobjBag mobjs,
    LevelStateRunner stateRunner,
    LevelGeomQueries geom,
    LevelCollision collision,
    LevelCombat combat,
    LevelDamage damage,
    LevelSectorSpecials specials,
    LevelEnemyAi enemyAi,
    LevelBossSpecials bossSpecials,
    LevelEvents events)
{
    private const uint TraceAngle = 0x0C000000u;
    private const uint FatSpread = BamAngle.Ang90 / 8u;

    /// <summary>Arch-vile corpse search and resurrection (<c>A_VileChase</c>).</summary>
    public void VileChase(EntMutIdx actor)
    {
        if (actor.MoveDir != 8 && TryResurrectNearbyCorpse(actor))
            return;

        enemyAi.Chase(actor);
    }

    /// <summary>Spawns Arch-vile flame on target (<c>A_VileTarget</c>).</summary>
    public void VileTarget(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target))
            return;

        enemyAi.FaceTarget(actor);
        var fire = spawner.SpawnMobj(target.Position, DoomMobjType.MT_FIRE);
        actor.TracerSlot = fire.Slot;
        fire.TargetSlot = actor.Slot;
        fire.TracerSlot = target.Slot;
        VileFire(fire);
    }

    /// <summary>Keeps Arch-vile fire positioned in front of its target (<c>A_Fire</c>).</summary>
    public void VileFire(EntMutIdx actor)
    {
        if (actor.TracerSlot < 0 || !thinkers.TryGet(actor.TracerSlot, out var dest))
            return;

        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var vile) || !geom.CheckSight(vile, dest))
            return;

        links.UnsetThingPosition(actor);
        var nx = dest.Position.X + Fixed16.Mul(24 * Fixed16.FracUnit, DoomTables.Cos(dest.Angle));
        var ny = dest.Position.Y + Fixed16.Mul(24 * Fixed16.FracUnit, DoomTables.Sin(dest.Angle));
        actor.Position = (nx, ny, dest.Position.Z);
        links.SetThingPosition(actor);
    }

    /// <summary>Arch-vile blast launching target upward (<c>A_VileAttack</c>).</summary>
    public void VileAttack(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target))
            return;

        enemyAi.FaceTarget(actor);

        if (!geom.CheckSight(actor, target))
            return;

        events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_barexp);
        damage.DamageMobj(target, actor.Slot, actor.Slot, 20);
        var mass = Math.Max(1, DoomInfoCatalog.GetMobjInfo(target.MobjType).Mass);
        target.Momentum = (target.Momentum.X, target.Momentum.Y, 1000 * Fixed16.FracUnit / mass);

        if (actor.TracerSlot >= 0 && thinkers.TryGet(actor.TracerSlot, out var fire))
        {
            var nx = target.Position.X - Fixed16.Mul(24 * Fixed16.FracUnit, DoomTables.Cos(actor.Angle));
            var ny = target.Position.Y - Fixed16.Mul(24 * Fixed16.FracUnit, DoomTables.Sin(actor.Angle));
            fire.Position = (nx, ny, fire.Position.Z);
            combat.RadiusAttack(fire, actor.Slot, 70);
        }
    }

    /// <summary>Mancubus twin fireball volley (<c>A_FatAttack1/2/3</c>).</summary>
    public void FatAttack(EntMutIdx actor, int volleyIndex)
    {
        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target))
            return;

        enemyAi.FaceTarget(actor);

        if (volleyIndex == 1)
        {
            actor.Angle += FatSpread;
            combat.SpawnMissile(actor, target, DoomMobjType.MT_FATSHOT);
            SpawnAngledFatShot(actor, target, FatSpread);
        }
        else if (volleyIndex == 2)
        {
            actor.Angle -= FatSpread;
            combat.SpawnMissile(actor, target, DoomMobjType.MT_FATSHOT);
            SpawnAngledFatShot(actor, target, BamAngle.Negate(FatSpread * 2u));
        }
        else
        {
            SpawnAngledFatShot(actor, target, BamAngle.Negate(FatSpread / 2u));
            SpawnAngledFatShot(actor, target, FatSpread / 2u);
        }
    }

    /// <summary>Revenant punch (<c>A_SkelFist</c>).</summary>
    public void SkelFist(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target))
            return;

        enemyAi.FaceTarget(actor);

        if (enemyAi.CheckMeleeRange(actor, target))
        {
            events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_skepch);
            damage.DamageMobj(target, actor.Slot, actor.Slot, ((random.PRandom() % 10) + 1) * 6);
        }
    }

    /// <summary>Spawns a Revenant homing rocket (<c>A_SkelMissile</c>).</summary>
    public void SkelMissile(EntMutIdx actor)
    {
        if (actor.TargetSlot < 0 || !thinkers.TryGet(actor.TargetSlot, out var target))
            return;

        enemyAi.FaceTarget(actor);
        actor.Position = (actor.Position.X, actor.Position.Y, actor.Position.Z + 16 * Fixed16.FracUnit);
        var missile = combat.SpawnMissile(actor, target, DoomMobjType.MT_TRACER);
        actor.Position = (actor.Position.X, actor.Position.Y, actor.Position.Z - 16 * Fixed16.FracUnit);
        missile.Position = (missile.Position.X + missile.Momentum.X, missile.Position.Y + missile.Momentum.Y, missile.Position.Z);
        missile.TracerSlot = target.Slot;
    }

    /// <summary>Steers a Revenant homing rocket every fourth tic (<c>A_Tracer</c>).</summary>
    public void Tracer(EntMutIdx actor)
    {
        if ((session.State.Totals.GameTic & 3) != 0)
            return;

        damage.SpawnPuff(actor.Position, 0);
        var smokePos = (actor.Position.X - actor.Momentum.X, actor.Position.Y - actor.Momentum.Y, actor.Position.Z);
        var smoke = spawner.SpawnMobj(smokePos, DoomMobjType.MT_SMOKE);
        smoke.Momentum = (0, 0, Fixed16.FracUnit);
        smoke.Tics = Math.Max(1, smoke.Tics - (random.PRandom() & 3));

        if (actor.TracerSlot < 0 || !thinkers.TryGet(actor.TracerSlot, out var dest) || dest.Health <= 0)
            return;

        SteerTracerToward(actor, dest);
    }

    /// <summary>Pain Elemental Lost Soul spawn (<c>A_PainAttack</c>/<c>A_PainDie</c>).</summary>
    public void PainShootSkull(EntMutIdx actor, uint angle)
    {
        var count = 0;

        foreach (var m in mobjs.Ents)
        {
            if (m.MobjType == DoomMobjType.MT_SKULL)
                count++;
        }

        if (count > 20)
            return;

        var skullRadius = DoomInfoCatalog.GetMobjInfo(DoomMobjType.MT_SKULL).Radius;
        var preStep = 4 * Fixed16.FracUnit + 3 * (actor.Radius + skullRadius) / 2;
        var sx = actor.Position.X + Fixed16.Mul(preStep, DoomTables.Cos(angle));
        var sy = actor.Position.Y + Fixed16.Mul(preStep, DoomTables.Sin(angle));
        var sz = actor.Position.Z + 8 * Fixed16.FracUnit;
        var skull = spawner.SpawnMobj((sx, sy, sz), DoomMobjType.MT_SKULL);

        if (!collision.TryMove(skull, (sx, sy), specials.CrossSpecialLine))
        {
            damage.DamageMobj(skull, actor.Slot, actor.Slot, 10000);
            return;
        }

        skull.TargetSlot = actor.TargetSlot;
        enemyAi.SkullAttack(skull);
    }

    /// <summary>Scans map spawn targets and plays Icon of Sin wakeup sound (<c>A_BrainAwake</c>).</summary>
    public void BrainAwake() => bossSpecials.BrainAwake();

    /// <summary>Fires a Monster Spawner cube at the next boss target (<c>A_BrainSpit</c>).</summary>
    public void BrainSpit(EntMutIdx actor) => bossSpecials.BrainSpit(actor);

    /// <summary>Ticks a flying spawn cube and materializes a random Doom II monster upon arrival (<c>A_SpawnFly</c>).</summary>
    public void SpawnFly(EntMutIdx cube) => bossSpecials.SpawnFly(cube);

    /// <summary>Commander Keen death opening tag-666 doors (<c>A_KeenDie</c>).</summary>
    public void KeenDie(EntMutIdx actor) => bossSpecials.KeenDie(actor);

    /// <summary>Handles E1M8, E2M8, E3M8, E4M6, E4M8, and MAP07 boss death triggers (<c>A_BossDeath</c>).</summary>
    public void BossDeath(EntMutIdx actor) => bossSpecials.BossDeath(actor);

    /// <summary>Plays a monster's randomized death scream (<c>A_Scream</c>).</summary>
    public void Scream(EntMutIdx actor) => bossSpecials.Scream(actor);

    /// <summary>Triggers the initial barrage of Icon of Sin death explosions (<c>A_BrainScream</c>).</summary>
    public void BrainScream(EntMutIdx actor) => bossSpecials.BrainScream(actor);

    /// <summary>Spawns random Icon of Sin death explosions (<c>A_BrainExplode</c>).</summary>
    public void BrainExplode(EntMutIdx actor) => bossSpecials.BrainExplode(actor);

    private bool TryResurrectNearbyCorpse(EntMutIdx actor)
    {
        var speed = DoomInfoCatalog.GetMobjInfo(actor.MobjType).Speed;
        var tryX = actor.Position.X + speed * LevelEnemyMovement.XSpeed[actor.MoveDir];
        var tryY = actor.Position.Y + speed * LevelEnemyMovement.YSpeed[actor.MoveDir];
        var org = map.BlockmapOrigin;
        var grid = map.Blockmap.GridSize;
        var r = LevelCollision.MaxRadius * 2;
        var xl = Math.Clamp((tryX - org.X - r) >> LevelMap.MapBlockShift, 0, grid.X - 1);
        var xh = Math.Clamp((tryX - org.X + r) >> LevelMap.MapBlockShift, 0, grid.X - 1);
        var yl = Math.Clamp((tryY - org.Y - r) >> LevelMap.MapBlockShift, 0, grid.Y - 1);
        var yh = Math.Clamp((tryY - org.Y + r) >> LevelMap.MapBlockShift, 0, grid.Y - 1);

        for (var bx = xl; bx <= xh; bx++)
        {
            for (var by = yl; by <= yh; by++)
            {
                var list = links.GetBlockThings(bx, by);

                for (var i = list.Count - 1; i >= 0; i--)
                {
                    if (!thinkers.TryGet(list[i], out var corpse) || !CanResurrect(tryX, tryY, corpse))
                        continue;

                    ResurrectCorpse(actor, corpse);
                    return true;
                }
            }
        }

        return false;
    }

    private static void SteerTracerToward(EntMutIdx actor, EntMutIdx dest)
    {
        var delta = (dest.Position.X - actor.Position.X, dest.Position.Y - actor.Position.Y);
        var exact = DoomTables.PointToAngle(delta);

        if (exact != actor.Angle)
        {
            if (exact - actor.Angle > BamAngle.Ang180)
            {
                actor.Angle -= TraceAngle;

                if (exact - actor.Angle < BamAngle.Ang180)
                    actor.Angle = exact;
            }
            else
            {
                actor.Angle += TraceAngle;

                if (exact - actor.Angle > BamAngle.Ang180)
                    actor.Angle = exact;
            }
        }

        var speed = DoomInfoCatalog.GetMobjInfo(actor.MobjType).Speed;
        var dist = Math.Max(1, Fixed16.ApproxDistance(delta) / Math.Max(1, speed));
        var slope = (dest.Position.Z + 40 * Fixed16.FracUnit - actor.Position.Z) / dist;
        var momZ = actor.Momentum.Z + (slope < actor.Momentum.Z ? -Fixed16.FracUnit / 8 : Fixed16.FracUnit / 8);
        var momX = Fixed16.Mul(speed, DoomTables.Cos(actor.Angle));
        var momY = Fixed16.Mul(speed, DoomTables.Sin(actor.Angle));
        actor.Momentum = (momX, momY, momZ);
    }

    private void SpawnAngledFatShot(EntMutIdx actor, EntMutIdx target, uint angleOffset)
    {
        var shot = combat.SpawnMissile(actor, target, DoomMobjType.MT_FATSHOT);
        shot.Angle += angleOffset;
        var speed = DoomInfoCatalog.GetMobjInfo(DoomMobjType.MT_FATSHOT).Speed;
        var momX = Fixed16.Mul(speed, DoomTables.Cos(shot.Angle));
        var momY = Fixed16.Mul(speed, DoomTables.Sin(shot.Angle));
        shot.Momentum = (momX, momY, shot.Momentum.Z);
    }

    private bool CanResurrect(int tryX, int tryY, EntMutIdx corpse)
    {
        if ((corpse.Flags & DoomMobjFlags.Corpse) == 0 || corpse.Tics != -1)
            return false;

        var info = DoomInfoCatalog.GetMobjInfo(corpse.MobjType);

        if (info.RaiseState == DoomStateId.S_NULL)
            return false;

        var maxDist = info.Radius + DoomInfoCatalog.GetMobjInfo(DoomMobjType.MT_VILE).Radius;

        if (Math.Abs(corpse.Position.X - tryX) > maxDist || Math.Abs(corpse.Position.Y - tryY) > maxDist)
            return false;

        corpse.Momentum = (0, 0, corpse.Momentum.Z);
        corpse.Height <<= 2;
        var fits = collision.CheckPosition(corpse, (corpse.Position.X, corpse.Position.Y));
        corpse.Height >>= 2;
        return fits;
    }

    private void ResurrectCorpse(EntMutIdx vile, EntMutIdx corpse)
    {
        var savedTarget = vile.TargetSlot;
        vile.TargetSlot = corpse.Slot;
        enemyAi.FaceTarget(vile);
        vile.TargetSlot = savedTarget;
        stateRunner.SetMobjState(vile, DoomStateId.S_VILE_HEAL1);
        events.EmitSound(corpse.Slot, (corpse.Position.X, corpse.Position.Y), DoomSfxId.sfx_slop);
        var info = DoomInfoCatalog.GetMobjInfo(corpse.MobjType);
        stateRunner.SetMobjState(corpse, info.RaiseState);
        corpse.Height <<= 2;
        corpse.Flags = info.Flags;
        corpse.Health = info.SpawnHealth;
        corpse.TargetSlot = -1;
    }
}

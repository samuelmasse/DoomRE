namespace DoomRE;

/// <summary>Damage, armor absorption, knockback, killing, item drops, and hit effects (<c>p_inter.c</c>/<c>p_mobj.c</c>).</summary>
[Level]
public class LevelDamage(
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelMobjSpawner spawner,
    LevelStateRunner stateRunner,
    LevelEvents events)
{
    private const int BaseThreshold = 100;

    private Action<WorldPlayerSession, EntMutIdx>? dropWeaponHandler;

    /// <summary>Binds weapon-lowering on player death during <see cref="LevelSimulation"/> initialization.</summary>
    public void BindDropWeaponHandler(Action<WorldPlayerSession, EntMutIdx> handler) => dropWeaponHandler = handler;

    /// <summary>Applies <paramref name="damage"/> to <paramref name="target"/> with armor, knockback, pain, and infighting.</summary>
    public void DamageMobj(EntMutIdx target, int inflictorSlot, int sourceSlot, int damage)
    {
        if ((target.Flags & DoomMobjFlags.Shootable) == 0 || target.Health <= 0)
            return;

        if ((target.Flags & DoomMobjFlags.SkullFly) != 0)
            target.Momentum = Vec3i.Zero;

        var playerIdx = target.PlayerIndex;
        var player = playerIdx >= 0 ? session.Players[playerIdx] : null;

        if (player != null && session.State.Rules.Skill == DoomSkill.Baby)
            damage >>= 1;

        ApplyThrust(target, inflictorSlot, sourceSlot, damage);

        if (player != null && !ApplyPlayerDefenses(player, target, sourceSlot, ref damage))
            return;

        target.Health -= damage;

        if (player != null)
            player.Data.Combat.Health = target.Health;

        if (target.Health <= 0)
        {
            KillMobj(sourceSlot, target);
            return;
        }

        var info = DoomInfoCatalog.GetMobjInfo(target.MobjType);

        if (random.PRandom() < info.PainChance && (target.Flags & DoomMobjFlags.SkullFly) == 0)
        {
            target.Flags |= DoomMobjFlags.JustHit;
            stateRunner.SetMobjState(target, info.PainState);
        }

        target.ReactionTime = 0;
        ApplyInfighting(target, sourceSlot);
    }

    /// <summary>Kills <paramref name="target"/>, credits kills/frags, drops monster weapons, and enters death/xdeath state.</summary>
    public void KillMobj(int sourceSlot, EntMutIdx target)
    {
        target.Flags &= ~(DoomMobjFlags.Shootable | DoomMobjFlags.Float | DoomMobjFlags.SkullFly);

        if (target.MobjType != DoomMobjType.MT_SKULL)
            target.Flags &= ~DoomMobjFlags.NoGravity;

        target.Flags |= DoomMobjFlags.Corpse | DoomMobjFlags.Dropoff;
        target.Height >>= 2;

        CreditKill(sourceSlot, target);
        HandlePlayerDeath(target);

        var info = DoomInfoCatalog.GetMobjInfo(target.MobjType);
        var deathState = target.Health < -info.SpawnHealth && info.XDeathState != DoomStateId.S_NULL
            ? info.XDeathState
            : info.DeathState;
        stateRunner.SetMobjState(target, deathState);

        var newTics = target.Tics - (random.PRandom() & 3);
        target.Tics = Math.Max(1, newTics);
        DropMonsterLoot(target);
    }

    /// <summary>Transitions a colliding projectile into its explosion state (<c>P_ExplodeMissile</c>).</summary>
    public void ExplodeMissile(EntMutIdx mo)
    {
        mo.Momentum = Vec3i.Zero;
        var info = DoomInfoCatalog.GetMobjInfo(mo.MobjType);
        stateRunner.SetMobjState(mo, info.DeathState);
        mo.Tics = Math.Max(1, mo.Tics - (random.PRandom() & 3));
        mo.Flags &= ~DoomMobjFlags.Missile;
        events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), info.DeathSound);
    }

    /// <summary>Spawns a bullet puff at <paramref name="position"/> (<c>P_SpawnPuff</c>).</summary>
    public void SpawnPuff(Vec3i position, int attackRange)
    {
        var z = position.Z + (random.PSubRandom() << 10);
        var puff = spawner.SpawnMobj((position.X, position.Y, z), DoomMobjType.MT_PUFF);
        puff.Momentum = (0, 0, Fixed16.FracUnit);
        puff.Tics = Math.Max(1, puff.Tics - (random.PRandom() & 3));

        if (attackRange == 64 * Fixed16.FracUnit)
            stateRunner.SetMobjState(puff, DoomStateId.S_PUFF3);
    }

    /// <summary>Spawns blood splatter scaled to <paramref name="damage"/> (<c>P_SpawnBlood</c>).</summary>
    public void SpawnBlood(Vec3i position, int damage)
    {
        var z = position.Z + (random.PSubRandom() << 10);
        var blood = spawner.SpawnMobj((position.X, position.Y, z), DoomMobjType.MT_BLOOD);
        blood.Momentum = (0, 0, Fixed16.FracUnit * 2);
        blood.Tics = Math.Max(1, blood.Tics - (random.PRandom() & 3));

        if (damage <= 12 && damage >= 9)
            stateRunner.SetMobjState(blood, DoomStateId.S_BLOOD2);
        else if (damage < 9)
            stateRunner.SetMobjState(blood, DoomStateId.S_BLOOD3);
    }

    private void ApplyThrust(EntMutIdx target, int inflictorSlot, int sourceSlot, int damage)
    {
        if (inflictorSlot < 0 || (target.Flags & DoomMobjFlags.NoClip) != 0)
            return;

        if (sourceSlot >= 0 && thinkers.TryGet(sourceSlot, out var src) && src.PlayerIndex >= 0
            && session.Players[src.PlayerIndex].Data.Combat.ReadyWeapon == DoomWeaponType.Chainsaw)
            return;

        if (!thinkers.TryGet(inflictorSlot, out var inflictor))
            return;

        var info = DoomInfoCatalog.GetMobjInfo(target.MobjType);

        if (info.Mass <= 0)
            return;

        var delta = (target.Position.X - inflictor.Position.X, target.Position.Y - inflictor.Position.Y);
        var ang = DoomTables.PointToAngle(delta);
        var thrust = damage * (Fixed16.FracUnit >> 3) * 100 / info.Mass;

        if (damage < 40 && damage > target.Health && target.Position.Z - inflictor.Position.Z > 64 * Fixed16.FracUnit
            && (random.PRandom() & 1) != 0)
        {
            ang += BamAngle.Ang180;
            thrust *= 4;
        }

        var mom = target.Momentum;
        target.Momentum = (
            mom.X + Fixed16.Mul(thrust, DoomTables.Cos(ang)),
            mom.Y + Fixed16.Mul(thrust, DoomTables.Sin(ang)),
            mom.Z);
    }

    private bool ApplyPlayerDefenses(WorldPlayerSession player, EntMutIdx target, int sourceSlot, ref int damage)
    {
        if (map.Sectors[target.Sector].Metrics.Special == 11 && damage >= target.Health)
            damage = target.Health - 1;

        if (damage < 1000 && ((player.Data.Meta.Cheats & DoomCheatFlags.GodMode) != 0
            || player.Powers[(int)DoomPowerType.Invulnerability] > 0))
            return false;

        if (player.Data.Combat.ArmorType != 0)
        {
            var saved = player.Data.Combat.ArmorType == 1 ? damage / 3 : damage / 2;

            if (player.Data.Combat.ArmorPoints <= saved)
            {
                saved = player.Data.Combat.ArmorPoints;
                player.Data.Combat.ArmorType = 0;
            }

            player.Data.Combat.ArmorPoints -= saved;
            damage -= saved;
        }

        player.Data.Combat.Health = Math.Max(0, player.Data.Combat.Health - damage);
        player.Data.AttackerSlot = sourceSlot;

        if (sourceSlot >= 0 && thinkers.TryGet(sourceSlot, out var srcMo))
            player.Data.AttackerPos = (srcMo.Position.X, srcMo.Position.Y);

        player.Data.View.DamageCount = Math.Min(100, player.Data.View.DamageCount + damage);
        return true;
    }

    private void ApplyInfighting(EntMutIdx target, int sourceSlot)
    {
        if ((target.Threshold != 0 && target.MobjType != DoomMobjType.MT_VILE)
            || sourceSlot < 0 || sourceSlot == target.Slot)
            return;

        if (!thinkers.TryGet(sourceSlot, out var source) || source.MobjType == DoomMobjType.MT_VILE)
            return;

        target.TargetSlot = sourceSlot;
        target.Threshold = BaseThreshold;
        var info = DoomInfoCatalog.GetMobjInfo(target.MobjType);

        if (target.State == info.SpawnState && info.SeeState != DoomStateId.S_NULL)
            stateRunner.SetMobjState(target, info.SeeState);
    }

    private void CreditKill(int sourceSlot, EntMutIdx target)
    {
        var killerPlayer = -1;

        if (sourceSlot >= 0 && thinkers.TryGet(sourceSlot, out var src) && src.PlayerIndex >= 0)
            killerPlayer = src.PlayerIndex;

        if (killerPlayer >= 0)
        {
            if ((target.Flags & DoomMobjFlags.CountKill) != 0)
                session.Players[killerPlayer].Data.Meta.KillCount++;

            if (target.PlayerIndex >= 0)
                session.Players[killerPlayer].Frags[target.PlayerIndex]++;
        }
        else if (!session.State.Rules.IsNetGame && (target.Flags & DoomMobjFlags.CountKill) != 0)
            session.Players[0].Data.Meta.KillCount++;

        if (target.PlayerIndex >= 0 && killerPlayer < 0)
            session.Players[target.PlayerIndex].Frags[target.PlayerIndex]--;
    }

    private void HandlePlayerDeath(EntMutIdx target)
    {
        if (target.PlayerIndex < 0)
            return;

        var player = session.Players[target.PlayerIndex];
        target.Flags &= ~DoomMobjFlags.Solid;
        player.Data.Combat.LifeState = DoomPlayerState.Dead;
        player.Data.Combat.Health = 0;
        dropWeaponHandler?.Invoke(player, target);

        if (target.PlayerIndex == session.State.Totals.ConsolePlayer)
            player.Data.View.FixedColormap = 0;
    }

    private void DropMonsterLoot(EntMutIdx target)
    {
        var dropType = target.MobjType switch
        {
            DoomMobjType.MT_WOLFSS or DoomMobjType.MT_POSSESSED => DoomMobjType.MT_CLIP,
            DoomMobjType.MT_SHOTGUY => DoomMobjType.MT_SHOTGUN,
            DoomMobjType.MT_CHAINGUY => DoomMobjType.MT_CHAINGUN,
            _ => (DoomMobjType)(-1),
        };

        if ((int)dropType < 0)
            return;

        var item = spawner.SpawnMobj((target.Position.X, target.Position.Y, LevelMobjSpawner.OnFloorZ), dropType);
        item.Flags |= DoomMobjFlags.Dropped;
    }
}

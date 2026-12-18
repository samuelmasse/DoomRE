namespace DoomRE;

/// <summary>Icon of Sin spawner, Commander Keen, episode/MAP07 boss deaths, and death screams (<c>p_enemy.c</c>).</summary>
[Level]
public class LevelBossSpecials(
    AppWadContent wadContent,
    WorldSession session,
    WorldRandom random,
    LevelThinkerOrder thinkers,
    LevelMobjSpawner spawner,
    LevelMobjBag mobjs,
    LevelStateRunner stateRunner,
    LevelCollision collision,
    LevelCombat combat,
    LevelSectorMovers movers,
    LevelSectorSpecials specials,
    LevelEnemyAi enemyAi,
    LevelEvents events)
{
    private readonly List<int> brainTargets = [];
    private int brainTargetOn;
    private int brainEasy;

    /// <summary>Scans map spawn targets and plays Icon of Sin wakeup sound (<c>A_BrainAwake</c>).</summary>
    public void BrainAwake()
    {
        brainTargets.Clear();
        brainTargetOn = 0;

        foreach (var slot in thinkers.ExecutionOrder)
        {
            if (thinkers.TryGet(slot, out var m) && m.IsMobj && m.MobjType == DoomMobjType.MT_BOSSTARGET)
                brainTargets.Add(m.Slot);
        }

        events.EmitGlobalSound(DoomSfxId.sfx_bossit);
    }

    /// <summary>Fires a Monster Spawner cube at the next boss target (<c>A_BrainSpit</c>).</summary>
    public void BrainSpit(EntMutIdx actor)
    {
        brainEasy ^= 1;

        if (session.State.Rules.Skill <= DoomSkill.Easy && brainEasy == 0)
            return;

        if (brainTargets.Count == 0)
            return;

        var targetSlot = brainTargets[brainTargetOn % brainTargets.Count];
        brainTargetOn = (brainTargetOn + 1) % brainTargets.Count;

        if (!thinkers.TryGet(targetSlot, out var targ))
            return;

        var cube = combat.SpawnMissile(actor, targ, DoomMobjType.MT_SPAWNSHOT);
        cube.TargetSlot = targetSlot;
        var stateTics = Math.Max(1, DoomInfoCatalog.GetState(cube.State).Tics);
        var dy = targ.Position.Y - actor.Position.Y;
        cube.ReactionTime = cube.Momentum.Y != 0 ? (dy / cube.Momentum.Y) / stateTics : 1;
        events.EmitGlobalSound(DoomSfxId.sfx_bospit);
    }

    /// <summary>Ticks a flying spawn cube and materializes a random Doom II monster upon arrival (<c>A_SpawnFly</c>).</summary>
    public void SpawnFly(EntMutIdx cube)
    {
        if (--cube.ReactionTime != 0)
            return;

        if (cube.TargetSlot < 0 || !thinkers.TryGet(cube.TargetSlot, out var targ))
            return;

        var fog = spawner.SpawnMobj(targ.Position, DoomMobjType.MT_SPAWNFIRE);
        events.EmitSound(fog.Slot, (targ.Position.X, targ.Position.Y), DoomSfxId.sfx_telept);
        var type = PickBrainMonster(random.PRandom());
        var monster = spawner.SpawnMobj(targ.Position, type);

        if (enemyAi.LookForPlayers(monster, true))
            stateRunner.SetMobjState(monster, DoomInfoCatalog.GetMobjInfo(type).SeeState);

        collision.TeleportMove(monster, (monster.Position.X, monster.Position.Y));
        spawner.RemoveMobj(cube);
    }

    /// <summary>Commander Keen death opening tag-666 doors (<c>A_KeenDie</c>).</summary>
    public void KeenDie(EntMutIdx actor)
    {
        actor.Flags &= ~DoomMobjFlags.Solid;

        foreach (var m in mobjs.Ents)
        {
            if (m.Slot != actor.Slot && m.MobjType == actor.MobjType && m.Health > 0)
                return;
        }

        movers.DoDoor(666, 3);
    }

    /// <summary>Handles E1M8, E2M8, E3M8, E4M6, E4M8, and MAP07 boss death triggers (<c>A_BossDeath</c>).</summary>
    public void BossDeath(EntMutIdx actor)
    {
        var ep = session.State.Episode;
        var mp = session.State.Map;

        if (wadContent.Identity.Mode == DoomGameMode.Commercial)
        {
            if (mp != 7 || (actor.MobjType != DoomMobjType.MT_FATSO && actor.MobjType != DoomMobjType.MT_BABY))
                return;
        }
        else if (!IsDoom1BossTrigger(ep, mp, actor.MobjType))
            return;

        if (!AnyPlayerAlive() || HasLivingSiblingBoss(actor))
            return;

        TriggerBossDeathEffect(actor.MobjType, ep, mp);
    }

    /// <summary>Plays a monster's randomized death scream (<c>A_Scream</c>).</summary>
    public void Scream(EntMutIdx actor)
    {
        var snd = DoomInfoCatalog.GetMobjInfo(actor.MobjType).DeathSound;

        if (snd == DoomSfxId.sfx_None)
            return;

        var chosen = snd switch
        {
            DoomSfxId.sfx_podth1 or DoomSfxId.sfx_podth2 or DoomSfxId.sfx_podth3 =>
                DoomSfxId.sfx_podth1 + (random.PRandom() % 3),
            DoomSfxId.sfx_bgdth1 or DoomSfxId.sfx_bgdth2 =>
                DoomSfxId.sfx_bgdth1 + (random.PRandom() % 2),
            _ => snd,
        };

        if (actor.MobjType is DoomMobjType.MT_SPIDER or DoomMobjType.MT_CYBORG)
            events.EmitGlobalSound(chosen);
        else events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), chosen);
    }

    /// <summary>Triggers the initial barrage of Icon of Sin death explosions (<c>A_BrainScream</c>).</summary>
    public void BrainScream(EntMutIdx actor)
    {
        var xStart = actor.Position.X - 196 * Fixed16.FracUnit;
        var xEnd = actor.Position.X + 320 * Fixed16.FracUnit;

        for (var x = xStart; x < xEnd; x += Fixed16.FracUnit * 8)
        {
            var y = actor.Position.Y - 320 * Fixed16.FracUnit;
            var z = 128 + random.PRandom() * 2 * Fixed16.FracUnit;
            var exp = spawner.SpawnMobj((x, y, z), DoomMobjType.MT_ROCKET);
            exp.Momentum = (0, 0, random.PRandom() * 512);
            stateRunner.SetMobjState(exp, DoomStateId.S_BRAINEXPLODE1);
            exp.Tics = Math.Max(1, exp.Tics - (random.PRandom() & 7));
        }

        events.EmitGlobalSound(DoomSfxId.sfx_bosdth);
    }

    /// <summary>Spawns random Icon of Sin death explosions (<c>A_BrainExplode</c>).</summary>
    public void BrainExplode(EntMutIdx actor)
    {
        var x = actor.Position.X + random.PSubRandom() * 2048;
        var y = actor.Position.Y;
        var z = 128 + random.PRandom() * 2 * Fixed16.FracUnit;
        var exp = spawner.SpawnMobj((x, y, z), DoomMobjType.MT_ROCKET);
        exp.Momentum = (0, 0, random.PRandom() * 512);
        stateRunner.SetMobjState(exp, DoomStateId.S_BRAINEXPLODE1);
        exp.Tics = Math.Max(1, exp.Tics - (random.PRandom() & 7));
    }

    private bool HasLivingSiblingBoss(EntMutIdx actor)
    {
        foreach (var m in mobjs.Ents)
        {
            if (m.Slot != actor.Slot && m.MobjType == actor.MobjType && m.Health > 0)
                return true;
        }

        return false;
    }

    private void TriggerBossDeathEffect(DoomMobjType type, int ep, int mp)
    {
        if (wadContent.Identity.Mode == DoomGameMode.Commercial)
        {
            if (type == DoomMobjType.MT_FATSO)
                movers.DoFloorByTag(666, 1);
            else movers.DoFloorByTag(667, 8);

            return;
        }

        if (ep == 1 && mp == 8)
            movers.DoFloorByTag(666, 1);
        else if (ep == 4 && mp == 6)
            movers.DoDoor(666, 6);
        else if (ep == 4 && mp == 8)
            movers.DoFloorByTag(666, 1);
        else specials.ExitLevel(false);
    }

    private bool AnyPlayerAlive()
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.PlayersInGame[i] && session.Players[i].Data.Combat.Health > 0)
                return true;
        }

        return false;
    }

    private static bool IsDoom1BossTrigger(int ep, int mp, DoomMobjType type) =>
        (ep == 1 && mp == 8 && type == DoomMobjType.MT_BRUISER)
        || (ep == 2 && mp == 8 && type == DoomMobjType.MT_CYBORG)
        || (ep == 3 && mp == 8 && type == DoomMobjType.MT_SPIDER)
        || (ep == 4 && mp == 6 && type == DoomMobjType.MT_CYBORG)
        || (ep == 4 && mp == 8 && type == DoomMobjType.MT_SPIDER);

    private static DoomMobjType PickBrainMonster(int r) => r switch
    {
        < 50 => DoomMobjType.MT_TROOP,
        < 90 => DoomMobjType.MT_SERGEANT,
        < 120 => DoomMobjType.MT_SHADOWS,
        < 130 => DoomMobjType.MT_PAIN,
        < 160 => DoomMobjType.MT_HEAD,
        < 162 => DoomMobjType.MT_VILE,
        < 172 => DoomMobjType.MT_UNDEAD,
        < 192 => DoomMobjType.MT_BABY,
        < 222 => DoomMobjType.MT_FATSO,
        < 246 => DoomMobjType.MT_KNIGHT,
        _ => DoomMobjType.MT_BRUISER,
    };
}

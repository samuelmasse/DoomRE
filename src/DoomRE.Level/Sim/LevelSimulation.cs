namespace DoomRE;

/// <summary>Deterministic 35 Hz DOOM level simulation driver (<c>p_tick.c</c>) and <c>A_*</c> action dispatcher.</summary>
[Level]
public class LevelSimulation(
    WorldSession session,
    LevelThinkerOrder thinkers,
    LevelMobjSpawner spawner,
    LevelCollision collision,
    LevelPlaneMover planeMover,
    LevelStateRunner stateRunner,
    LevelMobjTick mobjTick,
    LevelPlayerTick playerTick,
    LevelInteraction interaction,
    LevelCombat combat,
    LevelDamage damage,
    LevelSectorSpecials specials,
    LevelPsprites psprites,
    LevelEnemyAi enemyAi,
    LevelBossAi bossAi,
    LevelEvents events)
{
    private int levelTime;
    private double lastTickMs;

    /// <summary>Gets the number of 35 Hz simulation ticks elapsed on the current map.</summary>
    public int LevelTime => levelTime;
    /// <summary>Gets the CPU duration in milliseconds of the last completed simulation tick.</summary>
    public double LastTickMs => lastTickMs;

    /// <summary>Restores the saved map tick counter after loading a savegame.</summary>
    public void RestoreLevelTime(int ticks)
    {
        levelTime = ticks;
        planeMover.SetLevelTime(ticks);
    }

    /// <summary>Wires action dispatch, spawns initial sector specials, and raises initial player weapons.</summary>
    public void Initialize()
    {
        levelTime = 0;
        planeMover.SetLevelTime(0);
        stateRunner.BindActionHandler(DispatchMobjAction);
        damage.BindDropWeaponHandler(psprites.DropWeapon);
        specials.Initialize();

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.PlayersInGame[i])
                psprites.SetupPsprites(session.Players[i]);
        }
    }

    /// <summary>Advances the pure level simulation by exactly one 35 Hz tic using <paramref name="commands"/>.</summary>
    public void Tick(ReadOnlySpan<DoomTicCmd> commands)
    {
        if (session.State.IsPaused)
            return;

        var startTicks = Stopwatch.GetTimestamp();
        planeMover.SetLevelTime(levelTime);

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!session.PlayersInGame[i])
                continue;

            if (i < commands.Length)
                session.Players[i].Data.Cmd = commands[i];

            if (session.Players[i].Data.Combat.LifeState == DoomPlayerState.Reborn)
            {
                if (session.State.Rules.IsNetGame)
                {
                    RespawnNetPlayer(i);
                    continue;
                }

                session.State.PendingAction = DoomGameAction.LoadLevel;
                return;
            }

            playerTick.TickPlayer(i, levelTime);
        }

        thinkers.RunPass(StepThinker);
        specials.UpdateSpecials(levelTime);
        interaction.TickItemRespawns(session.State.Totals.GameTic);
        levelTime++;
        session.State.Totals.GameTic++;
        lastTickMs = Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds;
    }

    /// <summary>Computes the 16-bit lockstep consistency check value for player <paramref name="playerIndex"/>.</summary>
    public short ComputeConsistancy(int playerIndex)
    {
        var slot = session.Players[playerIndex].Data.MobjSlot;
        return thinkers.TryGet(slot, out var mo) ? (short)mo.Position.X : (short)0;
    }

    private void RespawnNetPlayer(int playerIndex)
    {
        var player = session.Players[playerIndex];

        if (thinkers.TryGet(player.Data.MobjSlot, out var corpse))
            corpse.PlayerIndex = -1;

        if (session.State.Rules.Deathmatch != 0)
            spawner.SpawnDeathmatchPlayer(playerIndex);
        else if (TryPickCoopStart(playerIndex, out var start))
            spawner.SpawnPlayer(playerIndex, start);
        else return;

        if (thinkers.TryGet(player.Data.MobjSlot, out var fresh))
        {
            collision.TeleportMove(fresh, (fresh.Position.X, fresh.Position.Y));
            var fogPos = new Vec3i(
                fresh.Position.X + 20 * DoomTables.Cos(fresh.Angle),
                fresh.Position.Y + 20 * DoomTables.Sin(fresh.Angle),
                fresh.Position.Z);
            var fog = spawner.SpawnMobj(fogPos, DoomMobjType.MT_TFOG);
            events.EmitSound(fog.Slot, (fogPos.X, fogPos.Y), DoomSfxId.sfx_telept);
        }

        psprites.SetupPsprites(player);
    }

    private bool TryPickCoopStart(int playerIndex, out WadMapThing start)
    {
        if (spawner.TryGetPlayerStart(playerIndex, out start))
            return true;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (spawner.TryGetPlayerStart(i, out start))
                return true;
        }

        start = default;
        return false;
    }

    private void StepThinker(int slot, EntMutIdx ent)
    {
        if (ent.IsMobj)
            mobjTick.TickMobj(ent, levelTime);
        else if (ent.IsSectorThinker)
            specials.TickSectorThinker(ent);
    }

    private void DispatchMobjAction(EntMutIdx actor, DoomActionId action)
    {
        if (DispatchEnemyAndBossAction(actor, action))
            return;

        DispatchUtilityAction(actor, action);
    }

    private bool DispatchEnemyAndBossAction(EntMutIdx actor, DoomActionId action)
    {
        switch (action)
        {
            case DoomActionId.A_Look: enemyAi.Look(actor); return true;
            case DoomActionId.A_Chase: enemyAi.Chase(actor); return true;
            case DoomActionId.A_FaceTarget: enemyAi.FaceTarget(actor); return true;
            case DoomActionId.A_PosAttack: enemyAi.PosAttack(actor); return true;
            case DoomActionId.A_SPosAttack: enemyAi.SPosAttack(actor); return true;
            case DoomActionId.A_CPosAttack: enemyAi.CPosAttack(actor); return true;
            case DoomActionId.A_CPosRefire: enemyAi.RefireCheck(actor, 40); return true;
            case DoomActionId.A_SpidRefire: enemyAi.RefireCheck(actor, 10); return true;
            case DoomActionId.A_TroopAttack: enemyAi.TroopAttack(actor); return true;
            case DoomActionId.A_SargAttack: enemyAi.SargAttack(actor); return true;
            case DoomActionId.A_HeadAttack: enemyAi.HeadAttack(actor); return true;
            case DoomActionId.A_BruisAttack: enemyAi.BruisAttack(actor); return true;
            case DoomActionId.A_SkullAttack: enemyAi.SkullAttack(actor); return true;
            case DoomActionId.A_CyberAttack: enemyAi.LaunchMissile(actor, DoomMobjType.MT_ROCKET); return true;
            case DoomActionId.A_BspiAttack: enemyAi.LaunchMissile(actor, DoomMobjType.MT_ARACHPLAZ); return true;
            case DoomActionId.A_FatRaise:
                enemyAi.FaceTarget(actor);
                events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_manatk);
                return true;
            case DoomActionId.A_FatAttack1: bossAi.FatAttack(actor, 1); return true;
            case DoomActionId.A_FatAttack2: bossAi.FatAttack(actor, 2); return true;
            case DoomActionId.A_FatAttack3: bossAi.FatAttack(actor, 3); return true;
            case DoomActionId.A_SkelWhoosh:
                enemyAi.FaceTarget(actor);
                events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), DoomSfxId.sfx_skeswg);
                return true;
            case DoomActionId.A_SkelFist: bossAi.SkelFist(actor); return true;
            case DoomActionId.A_SkelMissile: bossAi.SkelMissile(actor); return true;
            case DoomActionId.A_Tracer: bossAi.Tracer(actor); return true;
            case DoomActionId.A_VileChase: bossAi.VileChase(actor); return true;
            case DoomActionId.A_VileStart: EmitActorSound(actor, DoomSfxId.sfx_vilatk); return true;
            case DoomActionId.A_VileTarget: bossAi.VileTarget(actor); return true;
            case DoomActionId.A_Fire: bossAi.VileFire(actor); return true;
            case DoomActionId.A_StartFire: EmitActorSound(actor, DoomSfxId.sfx_flamst); bossAi.VileFire(actor); return true;
            case DoomActionId.A_FireCrackle: EmitActorSound(actor, DoomSfxId.sfx_flame); bossAi.VileFire(actor); return true;
            case DoomActionId.A_VileAttack: bossAi.VileAttack(actor); return true;
            default: return false;
        }
    }

    private void DispatchUtilityAction(EntMutIdx actor, DoomActionId action)
    {
        switch (action)
        {
            case DoomActionId.A_PainAttack:
                enemyAi.FaceTarget(actor);
                bossAi.PainShootSkull(actor, actor.Angle);
                break;
            case DoomActionId.A_PainDie:
                actor.Flags &= ~DoomMobjFlags.Solid;
                bossAi.PainShootSkull(actor, actor.Angle + BamAngle.Ang90);
                bossAi.PainShootSkull(actor, actor.Angle + BamAngle.Ang180);
                bossAi.PainShootSkull(actor, actor.Angle + BamAngle.Ang270);
                break;
            case DoomActionId.A_BrainAwake: bossAi.BrainAwake(); break;
            case DoomActionId.A_BrainPain: events.EmitGlobalSound(DoomSfxId.sfx_bospn); break;
            case DoomActionId.A_BrainSpit: bossAi.BrainSpit(actor); break;
            case DoomActionId.A_SpawnSound: EmitActorSound(actor, DoomSfxId.sfx_boscub); bossAi.SpawnFly(actor); break;
            case DoomActionId.A_SpawnFly: bossAi.SpawnFly(actor); break;
            case DoomActionId.A_BrainDie: specials.ExitLevel(false); break;
            case DoomActionId.A_BrainScream: bossAi.BrainScream(actor); break;
            case DoomActionId.A_BrainExplode: bossAi.BrainExplode(actor); break;
            case DoomActionId.A_KeenDie: bossAi.KeenDie(actor); break;
            case DoomActionId.A_BossDeath: bossAi.BossDeath(actor); break;
            case DoomActionId.A_Explode: combat.RadiusAttack(actor, actor.TargetSlot, 128); break;
            case DoomActionId.A_BFGSpray: psprites.BfgSpray(actor); break;
            case DoomActionId.A_Pain: EmitActorSound(actor, DoomInfoCatalog.GetMobjInfo(actor.MobjType).PainSound); break;
            case DoomActionId.A_Fall: actor.Flags &= ~DoomMobjFlags.Solid; break;
            case DoomActionId.A_Scream: bossAi.Scream(actor); break;
            case DoomActionId.A_XScream: EmitActorSound(actor, DoomSfxId.sfx_slop); break;
            case DoomActionId.A_PlayerScream:
                EmitActorSound(actor, actor.Health < -50 ? DoomSfxId.sfx_pdiehi : DoomSfxId.sfx_pldeth);
                break;
            case DoomActionId.A_Hoof: EmitActorSound(actor, DoomSfxId.sfx_hoof); enemyAi.Chase(actor); break;
            case DoomActionId.A_Metal: EmitActorSound(actor, DoomSfxId.sfx_metal); enemyAi.Chase(actor); break;
            case DoomActionId.A_BabyMetal: EmitActorSound(actor, DoomSfxId.sfx_bspwlk); enemyAi.Chase(actor); break;
        }
    }

    private void EmitActorSound(EntMutIdx actor, DoomSfxId sfx) =>
        events.EmitSound(actor.Slot, (actor.Position.X, actor.Position.Y), sfx);
}

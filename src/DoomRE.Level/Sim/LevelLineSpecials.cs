namespace DoomRE;

/// <summary>Walk-over, switch, gunshot linedef action dispatch, teleporters, and level exits (<c>p_spec/switch/telept.c</c>).</summary>
[Level]
public class LevelLineSpecials(
    AppWadContent wadContent,
    WorldSession session,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelMobjSpawner spawner,
    LevelCollision collision,
    LevelSectorLights lights,
    LevelSectorMovers movers,
    LevelSwitchButtons switchButtons,
    LevelEvents events)
{
    /// <summary>Triggers a walk-over (W1/WR) linedef special (<c>P_CrossSpecialLine</c>).</summary>
    public void CrossSpecialLine(int lineIndex, int side, EntMutIdx thing)
    {
        ref var line = ref map.Linedefs[lineIndex];

        if (thing.PlayerIndex < 0)
        {
            if (thing.MobjType is DoomMobjType.MT_ROCKET or DoomMobjType.MT_PLASMA or DoomMobjType.MT_BFG
                or DoomMobjType.MT_TROOPSHOT or DoomMobjType.MT_HEADSHOT or DoomMobjType.MT_BRUISERSHOT)
                return;

            if (line.Special is not (39 or 97 or 125 or 126 or 4 or 10 or 88))
                return;
        }

        if (ExecuteWalkOnce(lineIndex, side, thing, line.Special, line.Tag))
            line.Special = 0;
        else ExecuteWalkRepeat(lineIndex, side, thing, line.Special, line.Tag);
    }

    /// <summary>Triggers a player-used (S1/SR/D1/DR) linedef special (<c>P_UseSpecialLine</c>).</summary>
    public bool UseSpecialLine(EntMutIdx activator, int lineIndex, int side)
    {
        if (side != 0)
            return false;

        ref var line = ref map.Linedefs[lineIndex];

        if (activator.PlayerIndex < 0)
        {
            if ((line.Flags & DoomLineFlags.Secret) != 0 || line.Special is not (1 or 32 or 33 or 34))
                return false;
        }

        if (line.Special is 1 or 26 or 27 or 28 or 31 or 32 or 33 or 34 or 117 or 118)
        {
            movers.VerticalDoor(lineIndex, activator);
            return true;
        }

        return ExecuteSwitchSpecial(activator, lineIndex, ref line);
    }

    /// <summary>Triggers a gun-activated (G1/GR) linedef special (<c>P_ShootSpecialLine</c>).</summary>
    public void ShootSpecialLine(EntMutIdx shooter, int lineIndex)
    {
        ref var line = ref map.Linedefs[lineIndex];

        if (shooter.PlayerIndex < 0 && line.Special != 46)
            return;

        switch (line.Special)
        {
            case 24:
                movers.DoFloor(lineIndex, 2);
                switchButtons.ChangeSwitchTexture(lineIndex, false, false);
                line.Special = 0;
                break;
            case 46:
                movers.DoDoor(line.Tag, 3);
                switchButtons.ChangeSwitchTexture(lineIndex, true, false);
                break;
            case 47:
                movers.DoPlat(lineIndex, 4, 0);
                switchButtons.ChangeSwitchTexture(lineIndex, false, false);
                line.Special = 0;
                break;
        }
    }

    /// <summary>Teleports <paramref name="thing"/> to the teleport destination in a sector matching <paramref name="tag"/>.</summary>
    public bool DoTeleport(short tag, int side, EntMutIdx thing)
    {
        if ((thing.Flags & DoomMobjFlags.Missile) != 0 || side == 1)
            return false;

        var preserveZ = wadContent.Identity.Mission is DoomGameMission.Plutonia or DoomGameMission.Tnt;

        for (var secIdx = 0; secIdx < map.Sectors.Length; secIdx++)
        {
            if (map.Sectors[secIdx].Metrics.Tag != tag)
                continue;

            foreach (var slot in thinkers.ExecutionOrder)
            {
                if (!thinkers.TryGet(slot, out var dest) || !dest.IsMobj
                    || dest.MobjType != DoomMobjType.MT_TELEPORTMAN || dest.Sector != secIdx)
                    continue;

                return CompleteTeleport(thing, dest, preserveZ);
            }
        }

        return false;
    }

    /// <summary>Requests normal or secret map exit (<c>G_ExitLevel</c> / <c>G_SecretExitLevel</c>).</summary>
    public void ExitLevel(bool secret)
    {
        session.State.Totals.SecretExit = secret;
        session.State.PendingAction = DoomGameAction.Completed;
    }

    private bool CompleteTeleport(EntMutIdx thing, EntMutIdx dest, bool preserveZ)
    {
        var oldPos = thing.Position;

        if (!collision.TeleportMove(thing, (dest.Position.X, dest.Position.Y)))
            return false;

        var destZ = preserveZ ? thing.Position.Z : thing.FloorZ;
        thing.Position = (dest.Position.X, dest.Position.Y, destZ);

        if (thing.PlayerIndex >= 0)
        {
            var player = session.Players[thing.PlayerIndex];
            player.Data.View.ViewZ = thing.Position.Z + player.Data.View.ViewHeight;
            thing.ReactionTime = 18;
        }

        var fog1 = spawner.SpawnMobj(oldPos, DoomMobjType.MT_TFOG);
        events.EmitSound(fog1.Slot, (oldPos.X, oldPos.Y), DoomSfxId.sfx_telept);
        var destPos = new Vec3i(
            dest.Position.X + 20 * DoomTables.Cos(dest.Angle),
            dest.Position.Y + 20 * DoomTables.Sin(dest.Angle),
            thing.Position.Z);
        var fog2 = spawner.SpawnMobj(destPos, DoomMobjType.MT_TFOG);
        events.EmitSound(fog2.Slot, (destPos.X, destPos.Y), DoomSfxId.sfx_telept);
        thing.Angle = dest.Angle;
        thing.Momentum = Vec3i.Zero;
        return true;
    }

    private bool ExecuteWalkOnce(int lineIdx, int side, EntMutIdx thing, short special, short tag)
    {
        switch (special)
        {
            case 2: movers.DoDoor(tag, 3); return true;
            case 3: movers.DoDoor(tag, 2); return true;
            case 4: movers.DoDoor(tag, 0); return true;
            case 5: movers.DoFloor(lineIdx, 2); return true;
            case 6: movers.DoCeiling(tag, 3); return true;
            case 8: movers.BuildStairs(tag, false); return true;
            case 10: movers.DoPlat(lineIdx, 1, 0); return true;
            case 12: lights.LightTurnOn(tag, 0); return true;
            case 13: lights.LightTurnOn(tag, 255); return true;
            case 16: movers.DoDoor(tag, 1); return true;
            case 17: lights.StartLightStrobing(tag); return true;
            case 19: movers.DoFloor(lineIdx, 0); return true;
            case 22: movers.DoPlat(lineIdx, 4, 0); return true;
            case 25: movers.DoCeiling(tag, 2); return true;
            case 30: movers.DoFloor(lineIdx, 8); return true;
            case 35: lights.LightTurnOn(tag, 35); return true;
            case 36: movers.DoFloor(lineIdx, 9); return true;
            case 37: movers.DoFloor(lineIdx, 11); return true;
            case 38: movers.DoFloor(lineIdx, 1); return true;
            case 39: DoTeleport(tag, side, thing); return true;
            case 40: movers.DoCeiling(tag, 1); movers.DoFloor(lineIdx, 1); return true;
            case 44: movers.DoCeiling(tag, 0); return true;
            case 52: ExitLevel(false); return true;
            case 53: movers.DoPlat(lineIdx, 0, 0); return true;
            case 54: movers.StopPlat(tag); return true;
            case 56: movers.DoFloor(lineIdx, 5); return true;
            case 57: movers.StopCeilingCrush(tag); return true;
            case 58: movers.DoFloor(lineIdx, 6); return true;
            case 59: movers.DoFloor(lineIdx, 12); return true;
            case 100: movers.BuildStairs(tag, true); return true;
            case 104: lights.TurnTagLightsOff(tag); return true;
            case 108: movers.DoDoor(tag, 5); return true;
            case 109: movers.DoDoor(tag, 6); return true;
            case 110: movers.DoDoor(tag, 7); return true;
            case 119: movers.DoFloor(lineIdx, 4); return true;
            case 121: movers.DoPlat(lineIdx, 2, 0); return true;
            case 124: ExitLevel(true); return true;
            case 125: return TriggerMonsterTeleportOnce(tag, side, thing);
            case 130: movers.DoFloor(lineIdx, 10); return true;
            case 141: movers.DoCeiling(tag, 4); return true;
            default: return false;
        }
    }

    private bool TriggerMonsterTeleportOnce(short tag, int side, EntMutIdx thing)
    {
        if (thing.PlayerIndex >= 0)
            return false;

        DoTeleport(tag, side, thing);
        return true;
    }

    private void ExecuteWalkRepeat(int lineIdx, int side, EntMutIdx thing, short special, short tag)
    {
        switch (special)
        {
            case 72: movers.DoCeiling(tag, 0); break;
            case 73: movers.DoCeiling(tag, 2); break;
            case 74: movers.StopCeilingCrush(tag); break;
            case 75: movers.DoDoor(tag, 2); break;
            case 76: movers.DoDoor(tag, 1); break;
            case 77: movers.DoCeiling(tag, 3); break;
            case 79: lights.LightTurnOn(tag, 35); break;
            case 80: lights.LightTurnOn(tag, 0); break;
            case 81: lights.LightTurnOn(tag, 255); break;
            case 82: movers.DoFloor(lineIdx, 1); break;
            case 83: movers.DoFloor(lineIdx, 0); break;
            case 84: movers.DoFloor(lineIdx, 11); break;
            case 86: movers.DoDoor(tag, 3); break;
            case 87: movers.DoPlat(lineIdx, 0, 0); break;
            case 88: movers.DoPlat(lineIdx, 1, 0); break;
            case 89: movers.StopPlat(tag); break;
            case 90: movers.DoDoor(tag, 0); break;
            case 91: movers.DoFloor(lineIdx, 2); break;
            case 92: movers.DoFloor(lineIdx, 6); break;
            case 93: movers.DoFloor(lineIdx, 12); break;
            case 94: movers.DoFloor(lineIdx, 5); break;
            case 95: movers.DoPlat(lineIdx, 4, 0); break;
            case 96: movers.DoFloor(lineIdx, 8); break;
            case 97: DoTeleport(tag, side, thing); break;
            case 98: movers.DoFloor(lineIdx, 9); break;
            case 105: movers.DoDoor(tag, 5); break;
            case 106: movers.DoDoor(tag, 6); break;
            case 107: movers.DoDoor(tag, 7); break;
            case 120: movers.DoPlat(lineIdx, 2, 0); break;
            case 126:
                if (thing.PlayerIndex < 0)
                    DoTeleport(tag, side, thing);
                break;
            case 128: movers.DoFloor(lineIdx, 4); break;
            case 129: movers.DoFloor(lineIdx, 10); break;
        }
    }

    private bool ExecuteSwitchSpecial(EntMutIdx activator, int lineIdx, ref LevelLinedef line)
    {
        var sp = line.Special;
        var isExit = sp is 11 or 51;
        var repeatable = sp is 42 or 43 or 45 or 60 or 61 or 62 or 63 or 64 or 65 or 66 or 67 or 68 or 69 or 70
            or 99 or 114 or 115 or 116 or 123 or 132 or 134 or 136 or 138 or 139;

        if (!CheckLockedSwitch(sp, activator))
            return true;

        if (DispatchSwitchAction(lineIdx, sp, line.Tag))
        {
            // Vanilla v1.9 fix: emit exit sound before clearing special.
            switchButtons.ChangeSwitchTexture(lineIdx, repeatable, isExit);

            if (!repeatable)
                line.Special = 0;
        }

        return true;
    }

    private bool DispatchSwitchAction(int lineIdx, short sp, short tag) => sp switch
    {
        7 => movers.BuildStairs(tag, false),
        9 => movers.DoDonut(tag),
        11 => TriggerExit(false),
        14 => movers.DoPlat(lineIdx, 3, 32),
        15 => movers.DoPlat(lineIdx, 3, 24),
        18 => movers.DoFloor(lineIdx, 4),
        20 => movers.DoPlat(lineIdx, 4, 0),
        21 or 62 => movers.DoPlat(lineIdx, 1, 0),
        23 or 60 => movers.DoFloor(lineIdx, 1),
        29 or 63 => movers.DoDoor(tag, 0),
        41 or 43 => movers.DoCeiling(tag, 0),
        42 or 50 => movers.DoDoor(tag, 2),
        45 or 102 => movers.DoFloor(lineIdx, 0),
        49 => movers.DoCeiling(tag, 2),
        51 => TriggerExit(true),
        55 or 65 => movers.DoFloor(lineIdx, 5),
        61 or 103 => movers.DoDoor(tag, 3),
        64 or 101 => movers.DoFloor(lineIdx, 2),
        66 => movers.DoPlat(lineIdx, 3, 24),
        67 => movers.DoPlat(lineIdx, 3, 32),
        68 => movers.DoPlat(lineIdx, 4, 0),
        69 or 131 or 132 => movers.DoFloor(lineIdx, sp is 131 or 132 ? 10 : 4),
        70 or 71 => movers.DoFloor(lineIdx, 9),
        99 or 133 or 134 or 135 or 136 or 137 => movers.DoDoor(tag, 6),
        111 or 114 => movers.DoDoor(tag, 5),
        112 or 115 => movers.DoDoor(tag, 6),
        113 or 116 => movers.DoDoor(tag, 7),
        122 or 123 => movers.DoPlat(lineIdx, 2, 0),
        127 => movers.BuildStairs(tag, true),
        138 => TriggerLight(tag, 255),
        139 => TriggerLight(tag, 35),
        140 => movers.DoFloor(lineIdx, 7),
        _ => false,
    };

    private bool TriggerExit(bool secret)
    {
        ExitLevel(secret);
        return true;
    }

    private bool TriggerLight(short tag, int level)
    {
        lights.LightTurnOn(tag, level);
        return true;
    }

    private bool CheckLockedSwitch(short special, EntMutIdx activator)
    {
        if (activator.PlayerIndex < 0)
            return true;

        var p = session.Players[activator.PlayerIndex];

        if (special is 99 or 133 && !p.Cards[(int)DoomCard.BlueCard] && !p.Cards[(int)DoomCard.BlueSkull])
        {
            p.Data.Message = "You need a blue key to activate this object";
            events.EmitGlobalSound(DoomSfxId.sfx_oof);
            return false;
        }

        if (special is 134 or 135 && !p.Cards[(int)DoomCard.RedCard] && !p.Cards[(int)DoomCard.RedSkull])
        {
            p.Data.Message = "You need a red key to activate this object";
            events.EmitGlobalSound(DoomSfxId.sfx_oof);
            return false;
        }

        if (special is 136 or 137 && !p.Cards[(int)DoomCard.YellowCard] && !p.Cards[(int)DoomCard.YellowSkull])
        {
            p.Data.Message = "You need a yellow key to activate this object";
            events.EmitGlobalSound(DoomSfxId.sfx_oof);
            return false;
        }

        return true;
    }
}

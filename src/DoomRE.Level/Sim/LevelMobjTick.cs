namespace DoomRE;

/// <summary>Per-tic XY momentum, friction, Z gravity, and state countdown for map objects (<c>p_mobj.c</c>).</summary>
[Level]
public class LevelMobjTick(
    AppWadContent wadContent,
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelMobjSpawner spawner,
    LevelStateRunner stateRunner,
    LevelCollision collision,
    LevelSlideMove slideMove,
    LevelDamage damage,
    LevelSectorSpecials specials,
    LevelEvents events)
{
    private const int MaxMove = 30 * Fixed16.FracUnit;
    private const int Friction = 0xE800;
    private const int StopSpeed = 0x1000;
    private const int Gravity = Fixed16.FracUnit;
    private const int FloatSpeed = 4 * Fixed16.FracUnit;

    /// <summary>Advances one map object Ent by one 35 Hz tic (<c>P_MobjThinker</c>).</summary>
    public void TickMobj(EntMutIdx mo, int levelTime)
    {
        if (mo.Momentum.X != 0 || mo.Momentum.Y != 0 || (mo.Flags & DoomMobjFlags.SkullFly) != 0)
        {
            XYMovement(mo);

            if (mo.IsRemoved)
                return;
        }

        if (mo.Position.Z != mo.FloorZ || mo.Momentum.Z != 0)
        {
            ZMovement(mo);

            if (mo.IsRemoved)
                return;
        }

        if (mo.Tics > 0)
        {
            if (--mo.Tics == 0)
                stateRunner.SetMobjState(mo, DoomInfoCatalog.GetState(mo.State).NextState);

            return;
        }

        if (session.State.Rules.RespawnMonsters && (mo.Flags & DoomMobjFlags.CountKill) != 0)
            TickNightmareRespawn(mo, levelTime);
    }

    private void TickNightmareRespawn(EntMutIdx mo, int levelTime)
    {
        mo.MoveCount++;

        if (mo.MoveCount < 12 * WorldSession.TicRate || (levelTime & 31) != 0 || random.PRandom() > 4)
            return;

        var sp = mo.SpawnPoint;
        var x = Fixed16.FromInt(sp.Position.X);
        var y = Fixed16.FromInt(sp.Position.Y);

        if (!collision.CheckPosition(mo, (x, y)))
            return;

        var oldFog = spawner.SpawnMobj((mo.Position.X, mo.Position.Y, map.Sectors[mo.Sector].Metrics.FloorHeight), DoomMobjType.MT_TFOG);
        events.EmitSound(oldFog.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_telept);
        var subIdx = map.PointInSubsector((x, y));
        var newFog = spawner.SpawnMobj((x, y, map.Sectors[map.Subsectors[subIdx].Sector].Metrics.FloorHeight), DoomMobjType.MT_TFOG);
        events.EmitSound(newFog.Slot, (x, y), DoomSfxId.sfx_telept);

        var info = DoomInfoCatalog.GetMobjInfo(mo.MobjType);
        var z = (info.Flags & DoomMobjFlags.SpawnCeiling) != 0 ? LevelMobjSpawner.OnCeilingZ : LevelMobjSpawner.OnFloorZ;
        var fresh = spawner.SpawnMobj((x, y, z), mo.MobjType);
        fresh.SpawnPoint = sp;
        fresh.Angle = BamAngle.FromDegrees(sp.AngleDegrees);
        fresh.ReactionTime = 18;

        if ((sp.Options & 8) != 0)
            fresh.Flags |= DoomMobjFlags.Ambush;

        spawner.RemoveMobj(mo);
    }

    private void XYMovement(EntMutIdx mo)
    {
        var mom = mo.Momentum;

        if (mom.X == 0 && mom.Y == 0)
        {
            if ((mo.Flags & DoomMobjFlags.SkullFly) != 0)
            {
                mo.Flags &= ~DoomMobjFlags.SkullFly;
                mo.Momentum = Vec3i.Zero;
                stateRunner.SetMobjState(mo, DoomInfoCatalog.GetMobjInfo(mo.MobjType).SpawnState);
            }

            return;
        }

        var mx = Math.Clamp(mom.X, -MaxMove, MaxMove);
        var my = Math.Clamp(mom.Y, -MaxMove, MaxMove);
        mo.Momentum = (mx, my, mom.Z);
        var xMove = mx;
        var yMove = my;

        do
        {
            if (!StepXYSubMove(mo, ref xMove, ref yMove))
                return;
        } while (xMove != 0 || yMove != 0);

        ApplyGroundFriction(mo);
    }

    private bool StepXYSubMove(EntMutIdx mo, ref int xMove, ref int yMove)
    {
        int tryX;
        int tryY;

        if (xMove > MaxMove / 2 || yMove > MaxMove / 2)
        {
            tryX = mo.Position.X + xMove / 2;
            tryY = mo.Position.Y + yMove / 2;
            xMove >>= 1;
            yMove >>= 1;
        }
        else
        {
            tryX = mo.Position.X + xMove;
            tryY = mo.Position.Y + yMove;
            xMove = 0;
            yMove = 0;
        }

        if (collision.TryMove(mo, (tryX, tryY), specials.CrossSpecialLine))
            return true;

        if (mo.PlayerIndex >= 0)
            slideMove.SlideMove(mo, specials.CrossSpecialLine);
        else if ((mo.Flags & DoomMobjFlags.Missile) != 0)
        {
            if (IsSkyCeilingHit())
            {
                spawner.RemoveMobj(mo);
                return false;
            }

            damage.ExplodeMissile(mo);
        }
        else mo.Momentum = (0, 0, mo.Momentum.Z);

        return true;
    }

    private void ApplyGroundFriction(EntMutIdx mo)
    {
        var player = mo.PlayerIndex >= 0 ? session.Players[mo.PlayerIndex] : null;

        if (player != null && (player.Data.Meta.Cheats & DoomCheatFlags.NoMomentum) != 0)
        {
            mo.Momentum = (0, 0, mo.Momentum.Z);
            return;
        }

        if ((mo.Flags & (DoomMobjFlags.Missile | DoomMobjFlags.SkullFly)) != 0 || mo.Position.Z > mo.FloorZ)
            return;

        var mom = mo.Momentum;

        if ((mo.Flags & DoomMobjFlags.Corpse) != 0
            && (Math.Abs(mom.X) > Fixed16.FracUnit / 4 || Math.Abs(mom.Y) > Fixed16.FracUnit / 4)
            && mo.FloorZ != map.Sectors[mo.Sector].Metrics.FloorHeight)
            return;

        var idleCmd = player == null || (player.Data.Cmd.ForwardMove == 0 && player.Data.Cmd.SideMove == 0);

        if (Math.Abs(mom.X) < StopSpeed && Math.Abs(mom.Y) < StopSpeed && idleCmd)
        {
            if (player != null && (uint)(mo.State - DoomStateId.S_PLAY_RUN1) < 4u)
                stateRunner.SetMobjState(mo, DoomStateId.S_PLAY);

            mo.Momentum = (0, 0, mom.Z);
            return;
        }

        mo.Momentum = (Fixed16.Mul(mom.X, Friction), Fixed16.Mul(mom.Y, Friction), mom.Z);
    }

    private void ZMovement(EntMutIdx mo)
    {
        if (mo.PlayerIndex >= 0 && mo.Position.Z < mo.FloorZ)
        {
            var player = session.Players[mo.PlayerIndex];
            player.Data.View.ViewHeight -= mo.FloorZ - mo.Position.Z;
            player.Data.View.DeltaViewHeight = (WorldPlayerSession.DefaultViewHeight - player.Data.View.ViewHeight) >> 3;
        }

        var pos = mo.Position;
        var mom = mo.Momentum;
        var z = pos.Z + mom.Z;

        if ((mo.Flags & DoomMobjFlags.Float) != 0 && mo.TargetSlot >= 0
            && (mo.Flags & (DoomMobjFlags.SkullFly | DoomMobjFlags.InFloat)) == 0
            && thinkers.TryGet(mo.TargetSlot, out var target))
        {
            var dist = Fixed16.ApproxDistance((pos.X - target.Position.X, pos.Y - target.Position.Y));
            var delta = target.Position.Z + (mo.Height >> 1) - z;

            if (delta < 0 && dist < -(delta * 3))
                z -= FloatSpeed;
            else if (delta > 0 && dist < delta * 3)
                z += FloatSpeed;
        }

        if (z <= mo.FloorZ)
        {
            ResolveFloorHit(mo, pos, mom);
            return;
        }

        if ((mo.Flags & DoomMobjFlags.NoGravity) == 0)
            mom = (mom.X, mom.Y, mom.Z == 0 ? -Gravity * 2 : mom.Z - Gravity);

        if (z + mo.Height > mo.CeilingZ)
        {
            ResolveCeilingHit(mo, pos, mom);
            return;
        }

        mo.Position = (pos.X, pos.Y, z);
        mo.Momentum = mom;
    }

    private void ResolveFloorHit(EntMutIdx mo, Vec3i pos, Vec3i mom)
    {
        if ((mo.Flags & DoomMobjFlags.SkullFly) != 0 && wadContent.Identity.Mission != DoomGameMission.Doom2)
            mom = (mom.X, mom.Y, -mom.Z);

        if (mom.Z < 0)
        {
            if (mo.PlayerIndex >= 0 && mom.Z < -Gravity * 8)
            {
                session.Players[mo.PlayerIndex].Data.View.DeltaViewHeight = mom.Z >> 3;
                events.EmitSound(mo.Slot, (pos.X, pos.Y), DoomSfxId.sfx_oof);
            }

            mom = (mom.X, mom.Y, 0);
        }

        mo.Position = (pos.X, pos.Y, mo.FloorZ);
        mo.Momentum = mom;

        if ((mo.Flags & DoomMobjFlags.Missile) != 0 && (mo.Flags & DoomMobjFlags.NoClip) == 0)
            damage.ExplodeMissile(mo);
    }

    private void ResolveCeilingHit(EntMutIdx mo, Vec3i pos, Vec3i mom)
    {
        if (mom.Z > 0)
            mom = (mom.X, mom.Y, 0);

        var z = mo.CeilingZ - mo.Height;

        if ((mo.Flags & DoomMobjFlags.SkullFly) != 0)
            mom = (mom.X, mom.Y, -mom.Z);

        mo.Position = (pos.X, pos.Y, z);
        mo.Momentum = mom;

        if ((mo.Flags & DoomMobjFlags.Missile) != 0 && (mo.Flags & DoomMobjFlags.NoClip) == 0)
            damage.ExplodeMissile(mo);
    }

    private bool IsSkyCeilingHit()
    {
        if (collision.CeilingLine < 0)
            return false;

        ref readonly var line = ref map.Linedefs[collision.CeilingLine];
        return line.Sides.BackSector >= 0 && map.Sectors[line.Sides.BackSector].Metrics.CeilingPic == map.SkyFlatIndex;
    }
}

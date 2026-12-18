namespace DoomRE;

/// <summary>Per-tic player movement, view bobbing, weapon selection, use input, powerups, and death (<c>p_user.c</c>).</summary>
[Level]
public class LevelPlayerTick(
    AppWadContent wadContent,
    WorldSession session,
    LevelThinkerOrder thinkers,
    LevelStateRunner stateRunner,
    LevelSectorSpecials specials,
    LevelPsprites psprites)
{
    private const int MaxBob = 0x100000;
    private const uint Ang5 = BamAngle.Ang90 / 18u;

    /// <summary>Advances one active player slot by one 35 Hz simulation tick (<c>P_PlayerThink</c>).</summary>
    public void TickPlayer(int playerIndex, int levelTime)
    {
        var player = session.Players[playerIndex];

        if (!thinkers.TryGet(player.Data.MobjSlot, out var mo))
            return;

        if ((player.Data.Meta.Cheats & DoomCheatFlags.NoClip) != 0)
            mo.Flags |= DoomMobjFlags.NoClip;
        else mo.Flags &= ~DoomMobjFlags.NoClip;

        if ((mo.Flags & DoomMobjFlags.JustAttacked) != 0)
        {
            player.Data.Cmd.AngleTurn = 0;
            player.Data.Cmd.ForwardMove = 100;
            player.Data.Cmd.SideMove = 0;
            mo.Flags &= ~DoomMobjFlags.JustAttacked;
        }

        if (player.Data.Combat.LifeState == DoomPlayerState.Dead)
        {
            DeathThink(player, mo, levelTime);
            return;
        }

        if (mo.ReactionTime > 0)
            mo.ReactionTime--;
        else MovePlayer(player, mo);

        CalcHeight(player, mo, levelTime);
        specials.PlayerInSpecialSector(player, mo, levelTime);
        HandleWeaponSwitch(player);
        HandleUseButton(player, mo);
        psprites.MovePsprites(player, mo, levelTime);
        UpdatePowerupsAndFlashes(player, mo);
    }

    private void MovePlayer(WorldPlayerSession player, EntMutIdx mo)
    {
        var cmd = player.Data.Cmd;
        mo.Angle += (uint)(cmd.AngleTurn << 16);
        var onGround = mo.Position.Z <= mo.FloorZ;

        if (cmd.ForwardMove != 0 && onGround)
            Thrust(mo, mo.Angle, cmd.ForwardMove * 2048);

        if (cmd.SideMove != 0 && onGround)
            Thrust(mo, mo.Angle - BamAngle.Ang90, cmd.SideMove * 2048);

        if ((cmd.ForwardMove != 0 || cmd.SideMove != 0) && mo.State == DoomStateId.S_PLAY)
            stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_RUN1);
    }

    private static void Thrust(EntMutIdx mo, uint angle, int move)
    {
        var mom = mo.Momentum;
        mo.Momentum = (
            mom.X + Fixed16.Mul(move, DoomTables.Cos(angle)),
            mom.Y + Fixed16.Mul(move, DoomTables.Sin(angle)),
            mom.Z);
    }

    private static void CalcHeight(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        var mom = mo.Momentum;
        var bob = (Fixed16.Mul(mom.X, mom.X) + Fixed16.Mul(mom.Y, mom.Y)) >> 2;
        player.Data.View.Bob = Math.Min(bob, MaxBob);
        var onGround = mo.Position.Z <= mo.FloorZ;

        if ((player.Data.Meta.Cheats & DoomCheatFlags.NoMomentum) != 0 || !onGround)
        {
            player.Data.View.ViewZ = mo.Position.Z + player.Data.View.ViewHeight;
            return;
        }

        var angle = (BamAngle.FineAngles / 20 * levelTime) & BamAngle.FineMask;
        var bobDelta = Fixed16.Mul(player.Data.View.Bob / 2, DoomTables.FineSin(angle));

        if (player.Data.Combat.LifeState == DoomPlayerState.Live)
        {
            player.Data.View.ViewHeight += player.Data.View.DeltaViewHeight;

            if (player.Data.View.ViewHeight > WorldPlayerSession.DefaultViewHeight)
            {
                player.Data.View.ViewHeight = WorldPlayerSession.DefaultViewHeight;
                player.Data.View.DeltaViewHeight = 0;
            }

            if (player.Data.View.ViewHeight < WorldPlayerSession.DefaultViewHeight / 2)
            {
                player.Data.View.ViewHeight = WorldPlayerSession.DefaultViewHeight / 2;

                if (player.Data.View.DeltaViewHeight <= 0)
                    player.Data.View.DeltaViewHeight = 1;
            }

            if (player.Data.View.DeltaViewHeight != 0)
            {
                player.Data.View.DeltaViewHeight += Fixed16.FracUnit / 4;

                if (player.Data.View.DeltaViewHeight == 0)
                    player.Data.View.DeltaViewHeight = 1;
            }
        }

        var viewZ = mo.Position.Z + player.Data.View.ViewHeight + bobDelta;
        player.Data.View.ViewZ = Math.Min(viewZ, mo.CeilingZ - 4 * Fixed16.FracUnit);
    }

    private void DeathThink(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        psprites.MovePsprites(player, mo, levelTime);

        if (player.Data.View.ViewHeight > 6 * Fixed16.FracUnit)
            player.Data.View.ViewHeight = Math.Max(6 * Fixed16.FracUnit, player.Data.View.ViewHeight - Fixed16.FracUnit);

        player.Data.View.DeltaViewHeight = 0;
        CalcHeight(player, mo, levelTime);

        if (player.Data.AttackerSlot >= 0 && player.Data.AttackerSlot != mo.Slot)
        {
            if (thinkers.TryGet(player.Data.AttackerSlot, out var attacker))
                player.Data.AttackerPos = (attacker.Position.X, attacker.Position.Y);

            var atkPos = player.Data.AttackerPos;
            var angle = DoomTables.PointToAngle((atkPos.X - mo.Position.X, atkPos.Y - mo.Position.Y));
            var delta = angle - mo.Angle;

            if (delta < Ang5 || delta > BamAngle.Negate(Ang5))
            {
                mo.Angle = angle;

                if (player.Data.View.DamageCount > 0)
                    player.Data.View.DamageCount--;
            }
            else if (delta < BamAngle.Ang180)
                mo.Angle += Ang5;
            else mo.Angle -= Ang5;
        }
        else if (player.Data.View.DamageCount > 0)
            player.Data.View.DamageCount--;

        if ((player.Data.Cmd.Buttons & DoomTicCmd.BtUse) != 0)
            player.Data.Combat.LifeState = DoomPlayerState.Reborn;
    }

    private void HandleWeaponSwitch(WorldPlayerSession player)
    {
        var buttons = player.Data.Cmd.Buttons;

        if ((buttons & DoomTicCmd.BtChange) == 0)
            return;

        var requested = (DoomWeaponType)((buttons & DoomTicCmd.BtWeaponMask) >> DoomTicCmd.BtWeaponShift);

        if (requested == DoomWeaponType.Fist && player.WeaponsOwned[(int)DoomWeaponType.Chainsaw]
            && !(player.Data.Combat.ReadyWeapon == DoomWeaponType.Chainsaw && player.Powers[(int)DoomPowerType.Strength] > 0))
            requested = DoomWeaponType.Chainsaw;

        if (wadContent.Identity.Mode == DoomGameMode.Commercial && requested == DoomWeaponType.Shotgun
            && player.WeaponsOwned[(int)DoomWeaponType.SuperShotgun]
            && player.Data.Combat.ReadyWeapon != DoomWeaponType.SuperShotgun)
            requested = DoomWeaponType.SuperShotgun;

        if (player.WeaponsOwned[(int)requested] && requested != player.Data.Combat.ReadyWeapon)
        {
            if (requested is not (DoomWeaponType.Plasma or DoomWeaponType.Bfg)
                || wadContent.Identity.Mode != DoomGameMode.Shareware)
                player.Data.Combat.PendingWeapon = requested;
        }
    }

    private void HandleUseButton(WorldPlayerSession player, EntMutIdx mo)
    {
        if ((player.Data.Cmd.Buttons & DoomTicCmd.BtUse) != 0)
        {
            if (!player.Data.Combat.UseDown)
            {
                specials.UseLines(mo);
                player.Data.Combat.UseDown = true;
            }
        }
        else player.Data.Combat.UseDown = false;
    }

    private static void UpdatePowerupsAndFlashes(WorldPlayerSession player, EntMutIdx mo)
    {
        if (player.Powers[(int)DoomPowerType.Strength] > 0)
            player.Powers[(int)DoomPowerType.Strength]++;

        if (player.Powers[(int)DoomPowerType.Invulnerability] > 0)
            player.Powers[(int)DoomPowerType.Invulnerability]--;

        if (player.Powers[(int)DoomPowerType.Invisibility] > 0)
        {
            if (--player.Powers[(int)DoomPowerType.Invisibility] == 0)
                mo.Flags &= ~DoomMobjFlags.Shadow;
        }

        if (player.Powers[(int)DoomPowerType.Infrared] > 0)
            player.Powers[(int)DoomPowerType.Infrared]--;

        if (player.Powers[(int)DoomPowerType.IronFeet] > 0)
            player.Powers[(int)DoomPowerType.IronFeet]--;

        if (player.Data.View.DamageCount > 0)
            player.Data.View.DamageCount--;

        if (player.Data.View.BonusCount > 0)
            player.Data.View.BonusCount--;

        var invuln = player.Powers[(int)DoomPowerType.Invulnerability];
        var infra = player.Powers[(int)DoomPowerType.Infrared];

        if (invuln > 4 * 32 || (invuln & 8) != 0)
            player.Data.View.FixedColormap = WadColormap.InverseMapIndex;
        else if (infra > 4 * 32 || (infra & 8) != 0)
            player.Data.View.FixedColormap = 1;
        else player.Data.View.FixedColormap = 0;
    }
}

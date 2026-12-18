namespace DoomRE;

/// <summary>First-person weapon psprite state machine, raising/lowering, bobbing, and ammo switching (<c>p_pspr.c</c>).</summary>
[Level]
public class LevelPsprites(
    AppWadContent wadContent,
    LevelThinkerOrder thinkers,
    LevelStateRunner stateRunner,
    LevelCombat combat,
    LevelWeaponFire weaponFire,
    LevelEvents events)
{
    private const int LowerSpeed = 6 * Fixed16.FracUnit;
    private const int RaiseSpeed = 6 * Fixed16.FracUnit;
    private const int WeaponBottom = 128 * Fixed16.FracUnit;
    private const int WeaponTop = 32 * Fixed16.FracUnit;

    /// <summary>Initializes weapon and muzzle-flash psprites for a newly spawned player (<c>P_SetupPsprites</c>).</summary>
    public void SetupPsprites(WorldPlayerSession player)
    {
        for (var i = 0; i < WorldPlayerSession.PspriteCount; i++)
            player.Psprites[i] = default;

        player.Data.Combat.PendingWeapon = player.Data.Combat.ReadyWeapon;
        BringUpWeapon(player);
    }

    /// <summary>Ticks weapon and muzzle-flash psprite states for <paramref name="player"/> (<c>P_MovePsprites</c>).</summary>
    public void MovePsprites(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        for (var i = 0; i < WorldPlayerSession.PspriteCount; i++)
        {
            ref var psp = ref player.Psprites[i];

            if (psp.State == DoomStateId.S_NULL || psp.Tics < 0)
                continue;

            if (--psp.Tics == 0)
                SetPsprite(player, mo, i, DoomInfoCatalog.GetState(psp.State).NextState, levelTime);
        }

        player.Psprites[WorldPlayerSession.PspriteFlashSlot].Offset =
            player.Psprites[WorldPlayerSession.PspriteWeaponSlot].Offset;
    }

    /// <summary>Drops the current weapon off screen when the player dies (<c>P_DropWeapon</c>).</summary>
    public void DropWeapon(WorldPlayerSession player, EntMutIdx mo)
    {
        var down = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).DownState;
        SetPsprite(player, mo, WorldPlayerSession.PspriteWeaponSlot, down, 0);
    }

    /// <summary>Fires 40 invisible auto-aimed BFG tracers from the shooter's current position (<c>A_BFGSpray</c>).</summary>
    public void BfgSpray(EntMutIdx bfgBall) => weaponFire.BfgSpray(bfgBall);

    private void BringUpWeapon(WorldPlayerSession player)
    {
        if (player.Data.Combat.PendingWeapon == DoomWeaponType.NoChange)
            player.Data.Combat.PendingWeapon = player.Data.Combat.ReadyWeapon;

        if (player.Data.Combat.PendingWeapon == DoomWeaponType.Chainsaw
            && thinkers.TryGet(player.Data.MobjSlot, out var mo))
            events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_sawup);

        var upState = DoomInfoCatalog.GetWeapon(player.Data.Combat.PendingWeapon).UpState;
        player.Data.Combat.PendingWeapon = DoomWeaponType.NoChange;
        player.Psprites[WorldPlayerSession.PspriteWeaponSlot].Offset = (Fixed16.FracUnit, WeaponBottom);
        var mobj = thinkers.TryGet(player.Data.MobjSlot, out var m) ? m : default;
        SetPsprite(player, mobj, WorldPlayerSession.PspriteWeaponSlot, upState, 0);
    }

    private void SetFlashPsprite(WorldPlayerSession player, EntMutIdx mo, DoomStateId stateId, int levelTime) =>
        SetPsprite(player, mo, WorldPlayerSession.PspriteFlashSlot, stateId, levelTime);

    private void SetPsprite(WorldPlayerSession player, EntMutIdx mo, int slot, DoomStateId stateId, int levelTime)
    {
        ref var psp = ref player.Psprites[slot];
        var current = stateId;

        do
        {
            if (current == DoomStateId.S_NULL)
            {
                psp.State = DoomStateId.S_NULL;
                break;
            }

            var st = DoomInfoCatalog.GetState(current);
            psp.State = current;
            psp.Tics = st.Tics;

            if (st.Misc1 != 0)
                psp.Offset = (Fixed16.FromInt(st.Misc1), Fixed16.FromInt(st.Misc2));

            if (st.Action != DoomActionId.None && player.Data.MobjSlot >= 0)
                DispatchWeaponAction(player, mo, slot, st.Action, levelTime);

            if (psp.State == DoomStateId.S_NULL)
                break;

            current = DoomInfoCatalog.GetState(psp.State).NextState;
        } while (psp.Tics == 0);
    }

    private void DispatchWeaponAction(WorldPlayerSession player, EntMutIdx mo, int slot, DoomActionId action, int levelTime)
    {
        switch (action)
        {
            case DoomActionId.A_WeaponReady: ActionWeaponReady(player, mo, slot, levelTime); break;
            case DoomActionId.A_Lower: ActionLower(player, mo, slot, levelTime); break;
            case DoomActionId.A_Raise: ActionRaise(player, mo, slot, levelTime); break;
            case DoomActionId.A_ReFire: ActionReFire(player, mo, levelTime); break;
            case DoomActionId.A_CheckReload: CheckAmmo(player, mo, levelTime); break;
            case DoomActionId.A_Light0: player.Data.View.ExtraLight = 0; break;
            case DoomActionId.A_Light1: player.Data.View.ExtraLight = 1; break;
            case DoomActionId.A_Light2: player.Data.View.ExtraLight = 2; break;
            case DoomActionId.A_Punch: weaponFire.ActionPunch(player, mo); break;
            case DoomActionId.A_Saw: weaponFire.ActionSaw(mo); break;
            case DoomActionId.A_FirePistol: weaponFire.ActionFirePistol(player, mo, levelTime, SetFlashPsprite); break;
            case DoomActionId.A_FireShotgun: weaponFire.ActionFireShotgun(player, mo, levelTime, SetFlashPsprite); break;
            case DoomActionId.A_FireShotgun2: weaponFire.ActionFireShotgun2(player, mo, levelTime, SetFlashPsprite); break;
            case DoomActionId.A_FireCGun: weaponFire.ActionFireChainGun(player, mo, slot, levelTime, SetFlashPsprite); break;
            case DoomActionId.A_FireMissile: weaponFire.ActionFireMissile(player, mo); break;
            case DoomActionId.A_FirePlasma: weaponFire.ActionFirePlasma(player, mo, levelTime, SetFlashPsprite); break;
            case DoomActionId.A_BFGsound: events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_bfg); break;
            case DoomActionId.A_FireBFG: weaponFire.ActionFireBfg(player, mo); break;
            case DoomActionId.A_GunFlash: weaponFire.ActionGunFlash(player, mo, levelTime, SetFlashPsprite); break;
            case DoomActionId.A_OpenShotgun2: events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_dbopn); break;
            case DoomActionId.A_LoadShotgun2: events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_dbload); break;
            case DoomActionId.A_CloseShotgun2:
                events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_dbcls);
                ActionReFire(player, mo, levelTime);
                break;
        }
    }

    private void ActionWeaponReady(WorldPlayerSession player, EntMutIdx mo, int slot, int levelTime)
    {
        if (mo.State is DoomStateId.S_PLAY_ATK1 or DoomStateId.S_PLAY_ATK2)
            stateRunner.SetMobjState(mo, DoomStateId.S_PLAY);

        if (player.Data.Combat.ReadyWeapon == DoomWeaponType.Chainsaw
            && player.Psprites[slot].State == DoomStateId.S_SAW)
            events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_sawidl);

        if (player.Data.Combat.PendingWeapon != DoomWeaponType.NoChange || player.Data.Combat.Health <= 0)
        {
            var down = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).DownState;
            SetPsprite(player, mo, slot, down, levelTime);
            return;
        }

        if ((player.Data.Cmd.Buttons & DoomTicCmd.BtAttack) != 0)
        {
            var holdBlocked = player.Data.Combat.ReadyWeapon is DoomWeaponType.Missile or DoomWeaponType.Bfg;

            if (!player.Data.Combat.AttackDown || !holdBlocked)
            {
                player.Data.Combat.AttackDown = true;
                FireWeapon(player, mo, levelTime);
                return;
            }
        }
        else player.Data.Combat.AttackDown = false;

        var angle = (128 * levelTime) & BamAngle.FineMask;
        var sx = Fixed16.FracUnit + Fixed16.Mul(player.Data.View.Bob, DoomTables.FineCos(angle));
        var sy = WeaponTop + Fixed16.Mul(player.Data.View.Bob, DoomTables.FineSin(angle & (BamAngle.FineAngles / 2 - 1)));
        player.Psprites[slot].Offset = (sx, sy);
    }

    private void ActionLower(WorldPlayerSession player, EntMutIdx mo, int slot, int levelTime)
    {
        ref var psp = ref player.Psprites[slot];
        psp.Offset = (psp.Offset.X, psp.Offset.Y + LowerSpeed);

        if (psp.Offset.Y < WeaponBottom)
            return;

        if (player.Data.Combat.LifeState == DoomPlayerState.Dead)
        {
            psp.Offset = (psp.Offset.X, WeaponBottom);
            return;
        }

        if (player.Data.Combat.Health <= 0)
        {
            SetPsprite(player, mo, slot, DoomStateId.S_NULL, levelTime);
            return;
        }

        player.Data.Combat.ReadyWeapon = player.Data.Combat.PendingWeapon;
        BringUpWeapon(player);
    }

    private void ActionRaise(WorldPlayerSession player, EntMutIdx mo, int slot, int levelTime)
    {
        ref var psp = ref player.Psprites[slot];
        psp.Offset = (psp.Offset.X, psp.Offset.Y - RaiseSpeed);

        if (psp.Offset.Y > WeaponTop)
            return;

        psp.Offset = (psp.Offset.X, WeaponTop);
        SetPsprite(player, mo, slot, DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).ReadyState, levelTime);
    }

    private void ActionReFire(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        if ((player.Data.Cmd.Buttons & DoomTicCmd.BtAttack) != 0
            && player.Data.Combat.PendingWeapon == DoomWeaponType.NoChange
            && player.Data.Combat.Health > 0)
        {
            player.Data.Meta.Refire++;
            FireWeapon(player, mo, levelTime);
            return;
        }

        player.Data.Meta.Refire = 0;
        CheckAmmo(player, mo, levelTime);
    }

    private void FireWeapon(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        if (!CheckAmmo(player, mo, levelTime))
            return;

        stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_ATK1);
        var atk = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).AttackState;
        SetPsprite(player, mo, WorldPlayerSession.PspriteWeaponSlot, atk, levelTime);
        combat.NoiseAlert(mo, mo);
    }

    private bool CheckAmmo(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        var ammo = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).Ammo;

        if (ammo == DoomAmmoType.NoAmmo)
            return true;

        var needed = player.Data.Combat.ReadyWeapon switch
        {
            DoomWeaponType.Bfg => LevelWeaponFire.BfgCells,
            DoomWeaponType.SuperShotgun => 2,
            _ => 1,
        };

        if (player.Ammo[(int)ammo] >= needed)
            return true;

        player.Data.Combat.PendingWeapon = PickBestFallbackWeapon(player);
        var down = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).DownState;
        SetPsprite(player, mo, WorldPlayerSession.PspriteWeaponSlot, down, levelTime);
        return false;
    }

    private DoomWeaponType PickBestFallbackWeapon(WorldPlayerSession player)
    {
        if (player.WeaponsOwned[(int)DoomWeaponType.Plasma] && player.Ammo[(int)DoomAmmoType.Cell] > 0)
            return DoomWeaponType.Plasma;

        if (player.WeaponsOwned[(int)DoomWeaponType.SuperShotgun] && player.Ammo[(int)DoomAmmoType.Shell] > 2
            && wadContent.Identity.Mode == DoomGameMode.Commercial)
            return DoomWeaponType.SuperShotgun;

        if (player.WeaponsOwned[(int)DoomWeaponType.Chaingun] && player.Ammo[(int)DoomAmmoType.Clip] > 0)
            return DoomWeaponType.Chaingun;

        if (player.WeaponsOwned[(int)DoomWeaponType.Shotgun] && player.Ammo[(int)DoomAmmoType.Shell] > 0)
            return DoomWeaponType.Shotgun;

        if (player.Ammo[(int)DoomAmmoType.Clip] > 0)
            return DoomWeaponType.Pistol;

        if (player.WeaponsOwned[(int)DoomWeaponType.Chainsaw])
            return DoomWeaponType.Chainsaw;

        if (player.WeaponsOwned[(int)DoomWeaponType.Missile] && player.Ammo[(int)DoomAmmoType.Missile] > 0)
            return DoomWeaponType.Missile;

        if (player.WeaponsOwned[(int)DoomWeaponType.Bfg] && player.Ammo[(int)DoomAmmoType.Cell] > LevelWeaponFire.BfgCells)
            return DoomWeaponType.Bfg;

        return DoomWeaponType.Fist;
    }
}

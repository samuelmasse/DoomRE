namespace DoomRE;

/// <summary>Player weapon firing actions, hitscan spread, and BFG tracer spray (<c>p_pspr.c</c>).</summary>
[Level]
public class LevelWeaponFire(
    WorldRandom random,
    LevelThinkerOrder thinkers,
    LevelMobjSpawner spawner,
    LevelStateRunner stateRunner,
    LevelCombat combat,
    LevelDamage damage,
    LevelSectorSpecials specials,
    LevelEvents events)
{
    public const int BfgCells = 40;

    private int bulletSlope;

    /// <summary>Fires 40 invisible auto-aimed BFG tracers from the shooter's current position (<c>A_BFGSpray</c>).</summary>
    public void BfgSpray(EntMutIdx bfgBall)
    {
        if (bfgBall.TargetSlot < 0 || !thinkers.TryGet(bfgBall.TargetSlot, out var shooter))
            return;

        for (var i = 0; i < 40; i++)
        {
            var an = bfgBall.Angle - BamAngle.Ang90 / 2u + (BamAngle.Ang90 / 40u) * (uint)i;
            combat.AimLineAttack(shooter, an, 16 * 64 * Fixed16.FracUnit);

            if (combat.LastAimTargetSlot < 0 || !thinkers.TryGet(combat.LastAimTargetSlot, out var target))
                continue;

            spawner.SpawnMobj(
                (target.Position.X, target.Position.Y, target.Position.Z + (target.Height >> 2)),
                DoomMobjType.MT_EXTRABFG);
            var dmg = 0;

            for (var j = 0; j < 15; j++)
                dmg += (random.PRandom() & 7) + 1;

            damage.DamageMobj(target, shooter.Slot, shooter.Slot, dmg);
        }
    }

    /// <summary>Executes a melee fist punch (<c>A_Punch</c>).</summary>
    public void ActionPunch(WorldPlayerSession player, EntMutIdx mo)
    {
        var dmg = ((random.PRandom() % 10) + 1) << 1;

        if (player.Powers[(int)DoomPowerType.Strength] > 0)
            dmg *= 10;

        var angle = mo.Angle + (uint)(random.PSubRandom() << 18);
        var slope = combat.AimLineAttack(mo, angle, LevelCombat.MeleeRange);
        combat.LineAttack(mo, angle, LevelCombat.MeleeRange, slope, dmg, specials.ShootSpecialLine);

        if (combat.LastAimTargetSlot >= 0 && thinkers.TryGet(combat.LastAimTargetSlot, out var target))
        {
            events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_punch);
            mo.Angle = DoomTables.PointToAngle((target.Position.X - mo.Position.X, target.Position.Y - mo.Position.Y));
        }
    }

    /// <summary>Executes a chainsaw melee slash (<c>A_Saw</c>).</summary>
    public void ActionSaw(EntMutIdx mo)
    {
        var dmg = 2 * ((random.PRandom() % 10) + 1);
        var angle = mo.Angle + (uint)(random.PSubRandom() << 18);
        var slope = combat.AimLineAttack(mo, angle, LevelCombat.MeleeRange + 1);
        combat.LineAttack(mo, angle, LevelCombat.MeleeRange + 1, slope, dmg, specials.ShootSpecialLine);

        if (combat.LastAimTargetSlot < 0 || !thinkers.TryGet(combat.LastAimTargetSlot, out var target))
        {
            events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_sawful);
            return;
        }

        events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_sawhit);
        var targetAng = DoomTables.PointToAngle((target.Position.X - mo.Position.X, target.Position.Y - mo.Position.Y));
        var diff = targetAng - mo.Angle;

        if (diff > BamAngle.Ang180)
            mo.Angle = (int)diff < -(int)(BamAngle.Ang90 / 20u)
                ? targetAng + BamAngle.Ang90 / 21u
                : mo.Angle - BamAngle.Ang90 / 20u;
        else mo.Angle = diff > BamAngle.Ang90 / 20u
            ? targetAng - BamAngle.Ang90 / 21u
            : mo.Angle + BamAngle.Ang90 / 20u;

        mo.Flags |= DoomMobjFlags.JustAttacked;
    }

    /// <summary>Fires a pistol shot (<c>A_FirePistol</c>).</summary>
    public void ActionFirePistol(
        WorldPlayerSession player,
        EntMutIdx mo,
        int levelTime,
        Action<WorldPlayerSession, EntMutIdx, DoomStateId, int> setFlash)
    {
        events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_pistol);
        stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_ATK2);
        player.Ammo[(int)DoomAmmoType.Clip]--;
        setFlash(player, mo, DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).FlashState, levelTime);
        BulletSlope(mo);
        GunShot(mo, player.Data.Meta.Refire == 0);
    }

    /// <summary>Fires a 7-pellet shotgun blast (<c>A_FireShotgun</c>).</summary>
    public void ActionFireShotgun(
        WorldPlayerSession player,
        EntMutIdx mo,
        int levelTime,
        Action<WorldPlayerSession, EntMutIdx, DoomStateId, int> setFlash)
    {
        events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_shotgn);
        stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_ATK2);
        player.Ammo[(int)DoomAmmoType.Shell]--;
        setFlash(player, mo, DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).FlashState, levelTime);
        BulletSlope(mo);

        for (var i = 0; i < 7; i++)
            GunShot(mo, false);
    }

    /// <summary>Fires a 20-pellet super shotgun blast (<c>A_FireShotgun2</c>).</summary>
    public void ActionFireShotgun2(
        WorldPlayerSession player,
        EntMutIdx mo,
        int levelTime,
        Action<WorldPlayerSession, EntMutIdx, DoomStateId, int> setFlash)
    {
        events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_dshtgn);
        stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_ATK2);
        player.Ammo[(int)DoomAmmoType.Shell] -= 2;
        setFlash(player, mo, DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).FlashState, levelTime);
        BulletSlope(mo);

        for (var i = 0; i < 20; i++)
        {
            var dmg = 5 * ((random.PRandom() % 3) + 1);
            var angle = mo.Angle + (uint)(random.PSubRandom() << 19);
            var slope = bulletSlope + (random.PSubRandom() << 5);
            combat.LineAttack(mo, angle, LevelCombat.MissileRange, slope, dmg, specials.ShootSpecialLine);
        }
    }

    /// <summary>Fires a chaingun round (<c>A_FireCGun</c>).</summary>
    public void ActionFireChainGun(
        WorldPlayerSession player,
        EntMutIdx mo,
        int slot,
        int levelTime,
        Action<WorldPlayerSession, EntMutIdx, DoomStateId, int> setFlash)
    {
        events.EmitSound(mo.Slot, (mo.Position.X, mo.Position.Y), DoomSfxId.sfx_pistol);
        stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_ATK2);

        if (player.Ammo[(int)DoomAmmoType.Clip] <= 0)
            return;

        player.Ammo[(int)DoomAmmoType.Clip]--;
        var flash = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).FlashState
            + (player.Psprites[slot].State - DoomStateId.S_CHAIN1);
        setFlash(player, mo, flash, levelTime);
        BulletSlope(mo);
        GunShot(mo, player.Data.Meta.Refire == 0);
    }

    /// <summary>Fires a player rocket (<c>A_FireMissile</c>).</summary>
    public void ActionFireMissile(WorldPlayerSession player, EntMutIdx mo)
    {
        player.Ammo[(int)DoomAmmoType.Missile]--;
        combat.SpawnPlayerMissile(mo, DoomMobjType.MT_ROCKET);
    }

    /// <summary>Fires a plasma bolt (<c>A_FirePlasma</c>).</summary>
    public void ActionFirePlasma(
        WorldPlayerSession player,
        EntMutIdx mo,
        int levelTime,
        Action<WorldPlayerSession, EntMutIdx, DoomStateId, int> setFlash)
    {
        player.Ammo[(int)DoomAmmoType.Cell]--;
        var flash = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).FlashState + (random.PRandom() & 1);
        setFlash(player, mo, flash, levelTime);
        combat.SpawnPlayerMissile(mo, DoomMobjType.MT_PLASMA);
    }

    /// <summary>Fires a BFG9000 ball (<c>A_FireBFG</c>).</summary>
    public void ActionFireBfg(WorldPlayerSession player, EntMutIdx mo)
    {
        player.Ammo[(int)DoomAmmoType.Cell] -= BfgCells;
        combat.SpawnPlayerMissile(mo, DoomMobjType.MT_BFG);
    }

    /// <summary>Triggers weapon muzzle-flash overlay (<c>A_GunFlash</c>).</summary>
    public void ActionGunFlash(
        WorldPlayerSession player,
        EntMutIdx mo,
        int levelTime,
        Action<WorldPlayerSession, EntMutIdx, DoomStateId, int> setFlash)
    {
        stateRunner.SetMobjState(mo, DoomStateId.S_PLAY_ATK2);
        setFlash(player, mo, DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).FlashState, levelTime);
    }

    private void BulletSlope(EntMutIdx mo)
    {
        var an = mo.Angle;
        bulletSlope = combat.AimLineAttack(mo, an, 16 * 64 * Fixed16.FracUnit);

        if (combat.LastAimTargetSlot < 0)
        {
            an += 1u << 26;
            bulletSlope = combat.AimLineAttack(mo, an, 16 * 64 * Fixed16.FracUnit);

            if (combat.LastAimTargetSlot < 0)
            {
                an -= 2u << 26;
                bulletSlope = combat.AimLineAttack(mo, an, 16 * 64 * Fixed16.FracUnit);
            }
        }
    }

    private void GunShot(EntMutIdx mo, bool accurate)
    {
        var dmg = 5 * ((random.PRandom() % 3) + 1);
        var angle = mo.Angle;

        if (!accurate)
            angle += (uint)(random.PSubRandom() << 18);

        combat.LineAttack(mo, angle, LevelCombat.MissileRange, bulletSlope, dmg, specials.ShootSpecialLine);
    }
}

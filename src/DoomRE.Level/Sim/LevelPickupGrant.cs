namespace DoomRE;

/// <summary>Player inventory, ammo, armor, health, key, and powerup grant rules (<c>p_inter.c</c>).</summary>
[Level]
public class LevelPickupGrant(WorldSession session)
{
    private static readonly int[] ClipAmmo = [10, 4, 20, 1];

    /// <summary>Grants <paramref name="weapon"/> and its clip ammo (<c>P_GiveWeapon</c>).</summary>
    public bool GiveWeapon(WorldPlayerSession player, DoomWeaponType weapon, bool dropped)
    {
        var ammoType = DoomInfoCatalog.GetWeapon(weapon).Ammo;
        var gaveAmmo = ammoType != DoomAmmoType.NoAmmo && GiveAmmo(player, ammoType, dropped ? 1 : 2);
        var gaveWeapon = false;

        if (!player.WeaponsOwned[(int)weapon])
        {
            gaveWeapon = true;
            player.WeaponsOwned[(int)weapon] = true;
            player.Data.Combat.PendingWeapon = weapon;
        }

        if (session.State.Rules.IsNetGame && session.State.Rules.Deathmatch != 2 && !dropped)
            return gaveWeapon;

        return gaveWeapon || gaveAmmo;
    }

    /// <summary>Grants <paramref name="clips"/> clips of <paramref name="ammo"/> (<c>P_GiveAmmo</c>).</summary>
    public bool GiveAmmo(WorldPlayerSession player, DoomAmmoType ammo, int clips)
    {
        if (ammo == DoomAmmoType.NoAmmo)
            return false;

        var idx = (int)ammo;

        if (player.Ammo[idx] >= player.MaxAmmo[idx])
            return false;

        var amount = clips > 0 ? clips * ClipAmmo[idx] : ClipAmmo[idx] / 2;

        if (session.State.Rules.Skill is DoomSkill.Baby or DoomSkill.Nightmare)
            amount <<= 1;

        var oldAmmo = player.Ammo[idx];
        player.Ammo[idx] = Math.Min(player.MaxAmmo[idx], oldAmmo + amount);

        if (oldAmmo == 0)
            AutoSwitchFromEmpty(player, ammo);

        return true;
    }

    /// <summary>Grants up to 100 health (<c>P_GiveBody</c>).</summary>
    public bool GiveBody(WorldPlayerSession player, EntMutIdx mo, int num)
    {
        if (player.Data.Combat.Health >= WorldPlayerSession.MaxHealth)
            return false;

        player.Data.Combat.Health = Math.Min(WorldPlayerSession.MaxHealth, player.Data.Combat.Health + num);
        mo.Health = player.Data.Combat.Health;
        return true;
    }

    /// <summary>Grants green (1) or blue (2) armor (<c>P_GiveArmor</c>).</summary>
    public bool GiveArmor(WorldPlayerSession player, int armorType)
    {
        var hits = armorType * 100;

        if (player.Data.Combat.ArmorPoints >= hits)
            return false;

        player.Data.Combat.ArmorType = armorType;
        player.Data.Combat.ArmorPoints = hits;
        return true;
    }

    /// <summary>Grants a keycard or skull key (<c>P_GiveCard</c>).</summary>
    public bool GiveCard(WorldPlayerSession player, DoomCard card)
    {
        if (player.Cards[(int)card])
            return false;

        player.Data.View.BonusCount = LevelInteraction.BonusAdd;
        player.Cards[(int)card] = true;
        return true;
    }

    /// <summary>Activates a powerup (<c>P_GivePower</c>).</summary>
    public bool GivePower(WorldPlayerSession player, EntMutIdx mo, DoomPowerType power)
    {
        var idx = (int)power;

        switch (power)
        {
            case DoomPowerType.Invulnerability:
                player.Powers[idx] = 30 * WorldSession.TicRate;
                return true;
            case DoomPowerType.Invisibility:
                player.Powers[idx] = 60 * WorldSession.TicRate;
                mo.Flags |= DoomMobjFlags.Shadow;
                return true;
            case DoomPowerType.Infrared:
                player.Powers[idx] = 120 * WorldSession.TicRate;
                return true;
            case DoomPowerType.IronFeet:
                player.Powers[idx] = 60 * WorldSession.TicRate;
                return true;
            case DoomPowerType.Strength:
                GiveBody(player, mo, 100);
                player.Powers[idx] = 1;
                return true;
            default:
                if (player.Powers[idx] != 0)
                    return false;

                player.Powers[idx] = 1;
                return true;
        }
    }

    private static void AutoSwitchFromEmpty(WorldPlayerSession player, DoomAmmoType ammo)
    {
        var ready = player.Data.Combat.ReadyWeapon;

        if (ammo == DoomAmmoType.Clip && ready == DoomWeaponType.Fist)
            player.Data.Combat.PendingWeapon = player.WeaponsOwned[(int)DoomWeaponType.Chaingun]
                ? DoomWeaponType.Chaingun
                : DoomWeaponType.Pistol;
        else if (ammo == DoomAmmoType.Shell && ready is DoomWeaponType.Fist or DoomWeaponType.Pistol
            && player.WeaponsOwned[(int)DoomWeaponType.Shotgun])
            player.Data.Combat.PendingWeapon = DoomWeaponType.Shotgun;
        else if (ammo == DoomAmmoType.Cell && ready is DoomWeaponType.Fist or DoomWeaponType.Pistol
            && player.WeaponsOwned[(int)DoomWeaponType.Plasma])
            player.Data.Combat.PendingWeapon = DoomWeaponType.Plasma;
        else if (ammo == DoomAmmoType.Missile && ready == DoomWeaponType.Fist
            && player.WeaponsOwned[(int)DoomWeaponType.Missile])
            player.Data.Combat.PendingWeapon = DoomWeaponType.Missile;
    }
}

namespace DoomRE;

/// <summary>Item pickup touch dispatch and Deathmatch 2.0 respawn queue (<c>p_inter.c</c>).</summary>
[Level]
public class LevelInteraction(
    AppWadContent wadContent,
    WorldSession session,
    LevelMobjSpawner spawner,
    LevelPickupGrant grant,
    LevelEvents events)
{
    public const int BonusAdd = 6;
    private const int ItemRespawnTics = 30 * WorldSession.TicRate;

    private readonly Queue<(int RespawnTic, WadMapThing Thing)> respawnQueue = [];

    /// <summary>Processes a player touching a <see cref="DoomMobjFlags.Special"/> pickup item (<c>P_TouchSpecialThing</c>).</summary>
    public void TouchSpecialThing(EntMutIdx special, EntMutIdx toucher)
    {
        var delta = special.Position.Z - toucher.Position.Z;

        if (delta > toucher.Height || delta < -8 * Fixed16.FracUnit || toucher.Health <= 0 || toucher.PlayerIndex < 0)
            return;

        var player = session.Players[toucher.PlayerIndex];
        var sound = DoomSfxId.sfx_itemup;

        if (!ApplyPickup(player, toucher, special, ref sound))
            return;

        if ((special.Flags & DoomMobjFlags.CountItem) != 0)
            player.Data.Meta.ItemCount++;

        if (session.State.Rules.Deathmatch == 2 && (special.Flags & DoomMobjFlags.Dropped) == 0
            && special.MobjType is not (DoomMobjType.MT_INV or DoomMobjType.MT_INS))
            respawnQueue.Enqueue((session.State.Totals.GameTic + ItemRespawnTics, special.SpawnPoint));

        spawner.RemoveMobj(special);
        player.Data.View.BonusCount += BonusAdd;

        if (toucher.PlayerIndex == session.State.Totals.ConsolePlayer)
            events.EmitGlobalSound(sound);
    }

    /// <summary>Respawns queued Deathmatch 2.0 pickups once 30 seconds have elapsed (<c>P_RespawnSpecials</c>).</summary>
    public void TickItemRespawns(int currentTime)
    {
        if (session.State.Rules.Deathmatch != 2)
            return;

        while (respawnQueue.Count > 0 && respawnQueue.Peek().RespawnTic <= currentTime)
        {
            var (_, thing) = respawnQueue.Dequeue();
            var pos = new Vec3i(Fixed16.FromInt(thing.Position.X), Fixed16.FromInt(thing.Position.Y), LevelMobjSpawner.OnFloorZ);
            var fog = spawner.SpawnMobj(pos, DoomMobjType.MT_IFOG);
            events.EmitSound(fog.Slot, (pos.X, pos.Y), DoomSfxId.sfx_itmbk);
            spawner.SpawnMapThing(thing);
        }
    }

    /// <summary>Serializes the Deathmatch 2.0 item respawn queue to <paramref name="w"/>.</summary>
    public void WriteRespawnQueue(BinaryWriter w)
    {
        w.Write(respawnQueue.Count);

        foreach (var (tic, thing) in respawnQueue)
        {
            w.Write(tic);
            w.Write(thing.Position.X);
            w.Write(thing.Position.Y);
            w.Write(thing.AngleDegrees);
            w.Write(thing.Type);
            w.Write(thing.Options);
        }
    }

    /// <summary>Restores the Deathmatch 2.0 item respawn queue from <paramref name="r"/>.</summary>
    public void ReadRespawnQueue(BinaryReader r)
    {
        respawnQueue.Clear();
        var count = r.ReadInt32();

        for (var i = 0; i < count; i++)
        {
            var tic = r.ReadInt32();
            var pos = new Vec2i(r.ReadInt32(), r.ReadInt32());
            var thing = new WadMapThing(pos, r.ReadInt16(), r.ReadInt16(), r.ReadUInt16());
            respawnQueue.Enqueue((tic, thing));
        }
    }

    /// <summary>Grants <paramref name="weapon"/> and its clip ammo (<c>P_GiveWeapon</c>).</summary>
    public bool GiveWeapon(WorldPlayerSession player, DoomWeaponType weapon, bool dropped) =>
        grant.GiveWeapon(player, weapon, dropped);

    /// <summary>Grants <paramref name="clips"/> clips of <paramref name="ammo"/> (<c>P_GiveAmmo</c>).</summary>
    public bool GiveAmmo(WorldPlayerSession player, DoomAmmoType ammo, int clips) =>
        grant.GiveAmmo(player, ammo, clips);

    /// <summary>Grants up to 100 health (<c>P_GiveBody</c>).</summary>
    public bool GiveBody(WorldPlayerSession player, EntMutIdx mo, int num) =>
        grant.GiveBody(player, mo, num);

    /// <summary>Grants green (1) or blue (2) armor (<c>P_GiveArmor</c>).</summary>
    public bool GiveArmor(WorldPlayerSession player, int armorType) =>
        grant.GiveArmor(player, armorType);

    /// <summary>Grants a keycard or skull key (<c>P_GiveCard</c>).</summary>
    public bool GiveCard(WorldPlayerSession player, DoomCard card) =>
        grant.GiveCard(player, card);

    /// <summary>Activates a powerup (<c>P_GivePower</c>).</summary>
    public bool GivePower(WorldPlayerSession player, EntMutIdx mo, DoomPowerType power) =>
        grant.GivePower(player, mo, power);

    private bool ApplyPickup(WorldPlayerSession player, EntMutIdx mo, EntMutIdx special, ref DoomSfxId sound)
    {
        var dropped = (special.Flags & DoomMobjFlags.Dropped) != 0;

        if (TryApplyHealthOrArmor(player, mo, special.Sprite, ref sound, out var handled))
            return handled;

        if (TryApplyKeyOrPower(player, mo, special.Sprite, ref sound, out handled))
            return handled;

        return ApplyAmmoOrWeapon(player, special.Sprite, dropped, ref sound);
    }

    private bool TryApplyHealthOrArmor(
        WorldPlayerSession player,
        EntMutIdx mo,
        DoomSpriteId sprite,
        ref DoomSfxId sound,
        out bool result)
    {
        result = sprite switch
        {
            DoomSpriteId.SPR_ARM1 => PickupArmor(player, 1, "Picked up the armor."),
            DoomSpriteId.SPR_ARM2 => PickupArmor(player, 2, "Picked up the MegaArmor!"),
            DoomSpriteId.SPR_BON1 => PickupHealthBonus(player, mo, 1, "Picked up a health bonus."),
            DoomSpriteId.SPR_BON2 => PickupArmorBonus(player),
            DoomSpriteId.SPR_SOUL => PickupSoulSphere(player, mo, ref sound),
            DoomSpriteId.SPR_MEGA => PickupMegaSphere(player, mo, ref sound),
            DoomSpriteId.SPR_STIM => PickupHealth(player, mo, 10, "Picked up a stimpack."),
            DoomSpriteId.SPR_MEDI => PickupMedikit(player, mo),
            _ => false,
        };
        return sprite is DoomSpriteId.SPR_ARM1 or DoomSpriteId.SPR_ARM2 or DoomSpriteId.SPR_BON1 or DoomSpriteId.SPR_BON2
            or DoomSpriteId.SPR_SOUL or DoomSpriteId.SPR_MEGA or DoomSpriteId.SPR_STIM or DoomSpriteId.SPR_MEDI;
    }

    private bool TryApplyKeyOrPower(
        WorldPlayerSession player,
        EntMutIdx mo,
        DoomSpriteId sprite,
        ref DoomSfxId sound,
        out bool result)
    {
        switch (sprite)
        {
            case DoomSpriteId.SPR_BKEY: result = PickupKey(player, DoomCard.BlueCard, "Picked up a blue keycard."); return true;
            case DoomSpriteId.SPR_YKEY: result = PickupKey(player, DoomCard.YellowCard, "Picked up a yellow keycard."); return true;
            case DoomSpriteId.SPR_RKEY: result = PickupKey(player, DoomCard.RedCard, "Picked up a red keycard."); return true;
            case DoomSpriteId.SPR_BSKU: result = PickupKey(player, DoomCard.BlueSkull, "Picked up a blue skull key."); return true;
            case DoomSpriteId.SPR_YSKU: result = PickupKey(player, DoomCard.YellowSkull, "Picked up a yellow skull key."); return true;
            case DoomSpriteId.SPR_RSKU: result = PickupKey(player, DoomCard.RedSkull, "Picked up a red skull key."); return true;
            case DoomSpriteId.SPR_PINV:
                result = PickupPower(player, mo, DoomPowerType.Invulnerability, "Invulnerability!", ref sound);
                return true;
            case DoomSpriteId.SPR_PSTR:
                result = PickupBerserk(player, mo, ref sound);
                return true;
            case DoomSpriteId.SPR_PINS:
                result = PickupPower(player, mo, DoomPowerType.Invisibility, "Partial Invisibility", ref sound);
                return true;
            case DoomSpriteId.SPR_SUIT:
                result = PickupPower(player, mo, DoomPowerType.IronFeet, "Radiation Shielding Suit", ref sound);
                return true;
            case DoomSpriteId.SPR_PMAP:
                result = PickupPower(player, mo, DoomPowerType.AllMap, "Computer Area Map", ref sound);
                return true;
            case DoomSpriteId.SPR_PVIS:
                result = PickupPower(player, mo, DoomPowerType.Infrared, "Light Amplification Visor", ref sound);
                return true;
            default:
                result = false;
                return false;
        }
    }

    private bool ApplyAmmoOrWeapon(WorldPlayerSession player, DoomSpriteId sprite, bool dropped, ref DoomSfxId sound) =>
        sprite switch
        {
            DoomSpriteId.SPR_CLIP => PickupAmmo(player, DoomAmmoType.Clip, dropped ? 0 : 1, "Picked up a clip."),
            DoomSpriteId.SPR_AMMO => PickupAmmo(player, DoomAmmoType.Clip, 5, "Picked up a box of bullets."),
            DoomSpriteId.SPR_ROCK => PickupAmmo(player, DoomAmmoType.Missile, 1, "Picked up a rocket."),
            DoomSpriteId.SPR_BROK => PickupAmmo(player, DoomAmmoType.Missile, 5, "Picked up a box of rockets."),
            DoomSpriteId.SPR_CELL => PickupAmmo(player, DoomAmmoType.Cell, 1, "Picked up an energy cell."),
            DoomSpriteId.SPR_CELP => PickupAmmo(player, DoomAmmoType.Cell, 5, "Picked up an energy cell pack."),
            DoomSpriteId.SPR_SHEL => PickupAmmo(player, DoomAmmoType.Shell, 1, "Picked up 4 shotgun shells."),
            DoomSpriteId.SPR_SBOX => PickupAmmo(player, DoomAmmoType.Shell, 5, "Picked up a box of shotgun shells."),
            DoomSpriteId.SPR_BPAK => PickupBackpack(player),
            DoomSpriteId.SPR_BFUG => PickupWeapon(player, DoomWeaponType.Bfg, false, "You got the BFG9000! Oh, yes.", ref sound),
            DoomSpriteId.SPR_MGUN => PickupWeapon(player, DoomWeaponType.Chaingun, dropped, "You got the chaingun!", ref sound),
            DoomSpriteId.SPR_CSAW => PickupWeapon(player, DoomWeaponType.Chainsaw, false, "A chainsaw! Find some meat!", ref sound),
            DoomSpriteId.SPR_LAUN => PickupWeapon(player, DoomWeaponType.Missile, false, "You got the rocket launcher!", ref sound),
            DoomSpriteId.SPR_PLAS => PickupWeapon(player, DoomWeaponType.Plasma, false, "You got the plasma gun!", ref sound),
            DoomSpriteId.SPR_SHOT => PickupWeapon(player, DoomWeaponType.Shotgun, dropped, "You got the shotgun!", ref sound),
            DoomSpriteId.SPR_SGN2 => PickupWeapon(player, DoomWeaponType.SuperShotgun, dropped, "You got the super shotgun!", ref sound),
            _ => false,
        };

    private bool PickupArmor(WorldPlayerSession player, int type, string msg)
    {
        if (!grant.GiveArmor(player, type))
            return false;

        player.Data.Message = msg;
        return true;
    }

    private static bool PickupHealthBonus(WorldPlayerSession player, EntMutIdx mo, int add, string msg)
    {
        player.Data.Combat.Health = Math.Min(200, player.Data.Combat.Health + add);
        mo.Health = player.Data.Combat.Health;
        player.Data.Message = msg;
        return true;
    }

    private static bool PickupArmorBonus(WorldPlayerSession player)
    {
        player.Data.Combat.ArmorPoints = Math.Min(200, player.Data.Combat.ArmorPoints + 1);

        if (player.Data.Combat.ArmorType == 0)
            player.Data.Combat.ArmorType = 1;

        player.Data.Message = "Picked up an armor bonus.";
        return true;
    }

    private static bool PickupSoulSphere(WorldPlayerSession player, EntMutIdx mo, ref DoomSfxId sound)
    {
        sound = DoomSfxId.sfx_getpow;
        return PickupHealthBonus(player, mo, 100, "Supercharge!");
    }

    private bool PickupMegaSphere(WorldPlayerSession player, EntMutIdx mo, ref DoomSfxId sound)
    {
        if (wadContent.Identity.Mode != DoomGameMode.Commercial)
            return false;

        player.Data.Combat.Health = 200;
        mo.Health = 200;
        grant.GiveArmor(player, 2);
        player.Data.Message = "MegaSphere!";
        sound = DoomSfxId.sfx_getpow;
        return true;
    }

    private bool PickupHealth(WorldPlayerSession player, EntMutIdx mo, int amount, string msg)
    {
        if (!grant.GiveBody(player, mo, amount))
            return false;

        player.Data.Message = msg;
        return true;
    }

    private bool PickupMedikit(WorldPlayerSession player, EntMutIdx mo)
    {
        var low = player.Data.Combat.Health < 25;
        var msg = low ? "Picked up a medikit that you REALLY need!" : "Picked up a medikit.";
        return PickupHealth(player, mo, 25, msg);
    }

    private bool PickupBerserk(WorldPlayerSession player, EntMutIdx mo, ref DoomSfxId sound)
    {
        if (!PickupPower(player, mo, DoomPowerType.Strength, "Berserk!", ref sound))
            return false;

        if (player.Data.Combat.ReadyWeapon != DoomWeaponType.Fist)
            player.Data.Combat.PendingWeapon = DoomWeaponType.Fist;

        return true;
    }

    private bool PickupKey(WorldPlayerSession player, DoomCard card, string msg)
    {
        if (!player.Cards[(int)card])
            player.Data.Message = msg;

        grant.GiveCard(player, card);
        return !session.State.Rules.IsNetGame;
    }

    private bool PickupPower(WorldPlayerSession player, EntMutIdx mo, DoomPowerType power, string msg, ref DoomSfxId sound)
    {
        if (!grant.GivePower(player, mo, power))
            return false;

        player.Data.Message = msg;
        sound = DoomSfxId.sfx_getpow;
        return true;
    }

    private bool PickupAmmo(WorldPlayerSession player, DoomAmmoType ammo, int clips, string msg)
    {
        if (!grant.GiveAmmo(player, ammo, clips))
            return false;

        player.Data.Message = msg;
        return true;
    }

    private bool PickupBackpack(WorldPlayerSession player)
    {
        if (!player.Data.Meta.Backpack)
        {
            for (var i = 0; i < DoomInfoCatalog.AmmoTypeCount; i++)
                player.MaxAmmo[i] *= 2;

            player.Data.Meta.Backpack = true;
        }

        for (var i = 0; i < DoomInfoCatalog.AmmoTypeCount; i++)
            grant.GiveAmmo(player, (DoomAmmoType)i, 1);

        player.Data.Message = "Picked up a backpack full of ammo!";
        return true;
    }

    private bool PickupWeapon(WorldPlayerSession player, DoomWeaponType weapon, bool dropped, string msg, ref DoomSfxId sound)
    {
        if (!grant.GiveWeapon(player, weapon, dropped))
            return false;

        player.Data.Message = msg;
        sound = DoomSfxId.sfx_wpnup;
        return true;
    }
}

namespace DoomRE;

/// <summary>Persistent per-player inventory, vitals, view bob, psprites, and stats (<c>player_t</c>).</summary>
public class WorldPlayerSession
{
    public const int MaxHealth = 100;
    public const int DefaultViewHeight = 41 * Fixed16.FracUnit;
    public const int PspriteWeaponSlot = 0;
    public const int PspriteFlashSlot = 1;
    public const int PspriteCount = 2;

    private static readonly int[] DefaultMaxAmmo = [200, 50, 300, 50];

    private readonly int[] powers = new int[DoomInfoCatalog.PowerCount];
    private readonly bool[] cards = new bool[DoomInfoCatalog.CardCount];
    private readonly int[] frags = new int[WorldSession.MaxPlayers];
    private readonly bool[] weaponsOwned = new bool[DoomInfoCatalog.WeaponCount];
    private readonly int[] ammo = new int[DoomInfoCatalog.AmmoTypeCount];
    private readonly int[] maxAmmo = new int[DoomInfoCatalog.AmmoTypeCount];
    private readonly DoomPspriteState[] psprites = new DoomPspriteState[PspriteCount];
    private WorldPlayerState data;

    /// <summary>Gets the 6 powerup countdown/flag slots.</summary>
    public Span<int> Powers => powers;
    /// <summary>Gets the 6 keycard/skull ownership flags.</summary>
    public Span<bool> Cards => cards;
    /// <summary>Gets the 4-player frag counters.</summary>
    public Span<int> Frags => frags;
    /// <summary>Gets weapon ownership flags across all 9 weapons.</summary>
    public Span<bool> WeaponsOwned => weaponsOwned;
    /// <summary>Gets current ammunition counts across all 4 ammo types.</summary>
    public Span<int> Ammo => ammo;
    /// <summary>Gets maximum ammunition capacities across all 4 ammo types.</summary>
    public Span<int> MaxAmmo => maxAmmo;
    /// <summary>Gets weapon and muzzle-flash psprite overlay slots.</summary>
    public Span<DoomPspriteState> Psprites => psprites;

    /// <summary>Gets direct mutable access to the player's grouped scalar state.</summary>
    public ref WorldPlayerState Data => ref data;

    /// <summary>Initializes a fresh reborn player with pistol and 50 bullets (<c>G_PlayerReborn</c>).</summary>
    public void ResetReborn(int playerSlot)
    {
        var savedKills = data.Meta.KillCount;
        var savedItems = data.Meta.ItemCount;
        var savedSecrets = data.Meta.SecretCount;
        var savedDidSecret = data.Meta.DidSecret;

        powers.AsSpan().Clear();
        cards.AsSpan().Clear();
        weaponsOwned.AsSpan().Clear();
        ammo.AsSpan().Clear();
        DefaultMaxAmmo.AsSpan().CopyTo(maxAmmo);
        psprites.AsSpan().Clear();

        data = new()
        {
            View = new() { ViewHeight = DefaultViewHeight },
            Combat = new()
            {
                LifeState = DoomPlayerState.Live,
                Health = MaxHealth,
                ReadyWeapon = DoomWeaponType.Pistol,
                PendingWeapon = DoomWeaponType.Pistol,
                AttackDown = true,
                UseDown = true,
            },
            Meta = new()
            {
                KillCount = savedKills,
                ItemCount = savedItems,
                SecretCount = savedSecrets,
                ColormapSlot = playerSlot & 3,
                DidSecret = savedDidSecret,
            },
            MobjSlot = -1,
            AttackerSlot = -1,
        };
        weaponsOwned[(int)DoomWeaponType.Fist] = true;
        weaponsOwned[(int)DoomWeaponType.Pistol] = true;
        ammo[(int)DoomAmmoType.Clip] = 50;
    }

    /// <summary>Clears per-level powerups, keys, and flashes while preserving carried stats (<c>G_PlayerFinishLevel</c>).</summary>
    public void FinishLevel()
    {
        powers.AsSpan().Clear();
        cards.AsSpan().Clear();
        data.View.ExtraLight = 0;
        data.View.FixedColormap = 0;
        data.View.DamageCount = 0;
        data.View.BonusCount = 0;
        data.MobjSlot = -1;
        data.AttackerSlot = -1;
    }

    /// <summary>Clears per-level temporary fields while preserving carried weapons, ammo, health, and armor.</summary>
    public void PrepareForNextLevel()
    {
        cards.AsSpan().Clear();
        powers.AsSpan().Clear();
        data.Meta.KillCount = 0;
        data.Meta.ItemCount = 0;
        data.Meta.SecretCount = 0;
        data.View = new() { ViewHeight = DefaultViewHeight };
        data.Message = null;
        data.MobjSlot = -1;
        data.AttackerSlot = -1;
    }
}

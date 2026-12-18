namespace DoomRE;

/// <summary>Static weapon state machine descriptor (<c>weaponinfo_t</c>).</summary>
public readonly record struct DoomWeaponInfo(
    DoomAmmoType Ammo,
    DoomStateId UpState,
    DoomStateId DownState,
    DoomStateId ReadyState,
    DoomStateId AttackState,
    DoomStateId FlashState);

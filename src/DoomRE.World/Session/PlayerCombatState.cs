namespace DoomRE;

/// <summary>Player health, armor, weapon selection, and input-edge state.</summary>
public struct PlayerCombatState
{
    public DoomPlayerState LifeState;
    public int Health;
    public int ArmorPoints;
    public int ArmorType;
    public DoomWeaponType ReadyWeapon;
    public DoomWeaponType PendingWeapon;
    public bool AttackDown;
    public bool UseDown;
}

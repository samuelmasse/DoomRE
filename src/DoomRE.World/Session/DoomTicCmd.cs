namespace DoomRE;

/// <summary>Deterministic per-tic player input packet matching <c>ticcmd_t</c> for local play, demos, and lockstep netplay.</summary>
public struct DoomTicCmd
{
    public const byte BtAttack = 1;
    public const byte BtUse = 2;
    public const byte BtSpecial = 128;
    public const byte BtSpecialMask = 3;
    public const byte BtChange = 4;
    public const byte BtWeaponMask = 8 + 16 + 32;
    public const int BtWeaponShift = 3;
    public const byte BtsPause = 1;
    public const byte BtsSaveGame = 2;
    public const byte BtsSaveMask = 4 + 8 + 16;
    public const int BtsSaveShift = 2;

    /// <summary>Forward/backward movement thrust (-50..50).</summary>
    public sbyte ForwardMove;
    /// <summary>Strafe right/left thrust (-50..50).</summary>
    public sbyte SideMove;
    /// <summary>Signed 16-bit turning delta shifted into upper 16 bits of BAM angle.</summary>
    public short AngleTurn;
    /// <summary>Lockstep synchronization check value (player X low 16 bits).</summary>
    public short Consistancy;
    /// <summary>Optional multiplayer chat character queued in this tic.</summary>
    public byte ChatChar;
    /// <summary>Action and weapon-switch bitmask.</summary>
    public byte Buttons;
}

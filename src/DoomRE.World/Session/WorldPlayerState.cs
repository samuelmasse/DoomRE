namespace DoomRE;

/// <summary>Grouped scalar state for one player session (each sub-struct stays within 8 fields).</summary>
public struct WorldPlayerState
{
    public DoomTicCmd Cmd;
    public PlayerViewState View;
    public PlayerCombatState Combat;
    public PlayerMetaState Meta;
    public string? Message;
    public int MobjSlot;
    public int AttackerSlot;
    public Vec2i AttackerPos;
}

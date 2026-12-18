namespace DoomRE;

/// <summary>Single finite-state frame entry from DOOM's <c>states[]</c> table.</summary>
public readonly record struct DoomStateDef(
    DoomSpriteId Sprite,
    int Frame,
    int Tics,
    DoomActionId Action,
    DoomStateId NextState,
    int Misc1,
    int Misc2)
{
    public const int FullBrightFlag = 0x8000;
    public const int FrameMask = 0x7FFF;
}

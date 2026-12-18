namespace DoomRE;

/// <summary>Player eye height, bobbing, and visual screen-flash state.</summary>
public struct PlayerViewState
{
    public int ViewZ;
    public int ViewHeight;
    public int DeltaViewHeight;
    public int Bob;
    public int DamageCount;
    public int BonusCount;
    public int ExtraLight;
    public int FixedColormap;
}

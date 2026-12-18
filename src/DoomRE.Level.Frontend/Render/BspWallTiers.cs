namespace DoomRE;

/// <summary>Prepared wall geometry and vertical tier texture parameters for a clipped seg span.</summary>
public struct BspWallTiers
{
    public BspWallHeights Heights;
    public BspWallTierTex Mid;
    public BspWallTierTex Top;
    public BspWallTierTex Bottom;
    public bool MarkFloor;
    public bool MarkCeiling;
    public bool HasMasked;
}

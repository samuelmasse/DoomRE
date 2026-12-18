namespace DoomRE;

/// <summary>State payload for door, floor, ceiling, plat, and light sector thinkers.</summary>
public struct LevelSectorThinkerData
{
    public LevelSectorThinkerKind Kind;
    public int SectorIndex;
    public int SubType;
    public int Direction;
    public int Speed;
    public int TargetHeight;
    public int SecondaryHeight;
    public int Counter;
}

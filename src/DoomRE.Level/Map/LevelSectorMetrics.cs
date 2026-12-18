namespace DoomRE;

/// <summary>Runtime heights, flats, lighting, and tags for a map sector.</summary>
public struct LevelSectorMetrics
{
    public int FloorHeight;
    public int CeilingHeight;
    public int FloorPic;
    public int CeilingPic;
    public int LightLevel;
    public short Special;
    public short Tag;
    public int ValidCount;
}

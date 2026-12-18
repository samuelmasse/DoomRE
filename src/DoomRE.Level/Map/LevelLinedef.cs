namespace DoomRE;

/// <summary>Mutable runtime linedef (<c>line_t</c>) inside <see cref="LevelMap"/>.</summary>
public struct LevelLinedef
{
    public LevelLineGeometry Geo;
    public LevelLineSides Sides;
    public DoomLineFlags Flags;
    public short Special;
    public short Tag;
    public int ValidCount;
}

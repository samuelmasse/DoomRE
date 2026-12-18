namespace DoomRE;

/// <summary>Geometry endpoints and bounding box of a runtime linedef.</summary>
public struct LevelLineGeometry
{
    public int V1;
    public int V2;
    public Vec2i Delta;
    public Box2i BoundingBox;
    public DoomSlopeType SlopeType;
}

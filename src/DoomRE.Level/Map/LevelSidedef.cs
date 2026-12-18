namespace DoomRE;

/// <summary>Mutable runtime sidedef (<c>side_t</c>) with 16.16 fixed texture offsets and resolved texture indices.</summary>
public struct LevelSidedef
{
    public Vec2i TextureOffset;
    public int TopTexture;
    public int BottomTexture;
    public int MidTexture;
    public int SectorIndex;
}

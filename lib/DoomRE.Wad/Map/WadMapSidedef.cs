namespace DoomRE;

/// <summary>Raw SIDEDEFS lump entry specifying wall textures, offsets, and facing sector.</summary>
public readonly record struct WadMapSidedef(
    Vec2i TextureOffset,
    string TopTexture,
    string BottomTexture,
    string MidTexture,
    ushort Sector);

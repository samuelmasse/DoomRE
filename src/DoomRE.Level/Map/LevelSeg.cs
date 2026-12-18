namespace DoomRE;

/// <summary>Runtime BSP wall segment (<c>seg_t</c>) with 16.16 fixed offset and 32-bit BAM angle.</summary>
public readonly record struct LevelSeg(
    int V1,
    int V2,
    int Offset,
    uint Angle,
    int Sidedef,
    int Linedef,
    int FrontSector,
    int BackSector);

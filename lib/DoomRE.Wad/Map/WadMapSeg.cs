namespace DoomRE;

/// <summary>Raw SEGS lump entry representing a BSP-split segment of a linedef.</summary>
public readonly record struct WadMapSeg(
    ushort V1,
    ushort V2,
    short Angle,
    ushort Linedef,
    short Side,
    short Offset);

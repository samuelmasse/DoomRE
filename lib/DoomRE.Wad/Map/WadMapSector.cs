namespace DoomRE;

/// <summary>Raw SECTORS lump entry defining floor/ceiling heights, flats, lighting, and special.</summary>
public readonly record struct WadMapSector(
    short FloorHeight,
    short CeilingHeight,
    string FloorFlat,
    string CeilingFlat,
    short LightLevel,
    short Special,
    short Tag);

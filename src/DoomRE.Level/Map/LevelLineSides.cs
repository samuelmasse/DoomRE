namespace DoomRE;

/// <summary>Sidedef and front/back sector indices attached to a linedef.</summary>
public readonly record struct LevelLineSides(int RightSidedef, int LeftSidedef, int FrontSector, int BackSector);

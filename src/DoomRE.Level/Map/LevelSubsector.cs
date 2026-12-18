namespace DoomRE;

/// <summary>Runtime BSP leaf subsector (<c>subsector_t</c>).</summary>
public readonly record struct LevelSubsector(int Sector, int SegCount, int FirstSeg);

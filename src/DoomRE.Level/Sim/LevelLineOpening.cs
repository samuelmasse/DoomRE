namespace DoomRE;

/// <summary>Vertical opening bounds computed across a two-sided linedef (<c>P_LineOpening</c>).</summary>
public readonly record struct LevelLineOpening(int OpenTop, int OpenBottom, int OpenRange, int LowFloor);

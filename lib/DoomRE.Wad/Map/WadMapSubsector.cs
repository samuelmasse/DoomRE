namespace DoomRE;

/// <summary>Raw SSECTORS lump entry listing a contiguous range of segs.</summary>
public readonly record struct WadMapSubsector(ushort SegCount, ushort FirstSeg);

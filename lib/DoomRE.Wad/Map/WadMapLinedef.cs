namespace DoomRE;

/// <summary>Raw LINEDEFS lump entry connecting two vertices with flags, action special, and sidedefs.</summary>
public readonly record struct WadMapLinedef(
    ushort V1,
    ushort V2,
    ushort Flags,
    short Special,
    short Tag,
    short RightSidedef,
    short LeftSidedef);

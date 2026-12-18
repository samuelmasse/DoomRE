namespace DoomRE;

/// <summary>Static 32-byte world vertex for walls, floors, ceilings, sky-hack masks, and masked midtextures.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GpuWorldVertex(Vec2 worldXY, Vec2 texCoord, Vec2i sectorIds, Vec2u sideAndKind)
{
    public const uint KindFloor = 0u;
    public const uint KindCeiling = 1u;
    public const uint KindMid1Sided = 2u;
    public const uint KindUpper = 3u;
    public const uint KindLower = 4u;
    public const uint KindMaskedMid = 5u;
    public const uint KindSkyMask = 6u;
    public const uint FlagTopVertex = 1u << 4;
    public const uint FlagDontPegTop = 1u << 5;
    public const uint FlagDontPegBottom = 1u << 6;
    public const uint ContrastDarker = 1u << 8;
    public const uint ContrastBrighter = 2u << 8;

    public readonly Vec2 WorldXY = worldXY;
    public readonly Vec2 TexCoord = texCoord;
    public readonly Vec2i SectorIds = sectorIds;
    public readonly Vec2u SideAndKind = sideAndKind;
}

namespace DoomRE;

/// <summary>Indexed 24-byte 2D vertex for native-resolution patches, weapon psprites, status bar, and vector automap lines.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Gpu2DVertex(Vec2 posPx, Vec2 texCoord, uint texId, uint packedFlags)
{
    public const uint SolidTexId = 0xFFFFFFFFu;
    public const uint FlagTiled = 1u << 16;
    public const int TranslationShift = 17;

    public readonly Vec2 PosPx = posPx;
    public readonly Vec2 TexCoord = texCoord;
    public readonly uint TexId = texId;
    public readonly uint PackedFlags = packedFlags;
}

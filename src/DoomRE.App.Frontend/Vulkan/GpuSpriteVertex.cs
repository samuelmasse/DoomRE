namespace DoomRE;

/// <summary>Dynamic 28-byte billboard vertex for 3D sprites and Spectre fuzz quads.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GpuSpriteVertex(Vec3 worldPos, Vec2 texCoord, uint texId, uint lightAndFlags)
{
    public const uint FlagFullBright = 1u << 8;
    public const int TranslationShift = 9;
    public const uint FlagScreenSpace = 1u << 11;

    public readonly Vec3 WorldPos = worldPos;
    public readonly Vec2 TexCoord = texCoord;
    public readonly uint TexId = texId;
    public readonly uint LightAndFlags = lightAndFlags;
}

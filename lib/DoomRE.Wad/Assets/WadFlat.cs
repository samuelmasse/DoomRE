namespace DoomRE;

/// <summary>Decoded 64x64 8-bit indexed DOOM floor/ceiling flat texture.</summary>
public class WadFlat(string name, byte[] pixels)
{
    /// <summary>Gets the uppercase flat lump name.</summary>
    public string Name => name;
    /// <summary>Gets the 4096-byte row-major 64x64 indexed pixel buffer.</summary>
    public ReadOnlySpan<byte> Pixels => pixels;
}

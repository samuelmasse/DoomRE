namespace DoomRE;

/// <summary>Decoded 14-palette PLAYPAL table and DOOM's five gamma correction ramps.</summary>
public class WadPaletteSet
{
    public const int PaletteCount = 14;
    public const int ColorsPerPalette = 256;
    public const int GammaLevels = 5;
    public const int BytesPerPalette = ColorsPerPalette * 3;

    private static readonly byte[][] GammaTables = BuildGammaTables();

    private readonly byte[] rawRgb;

    /// <summary>Gets the number of palettes available in PLAYPAL.</summary>
    public int Count => rawRgb.Length / BytesPerPalette;

    private WadPaletteSet(byte[] rawRgb)
    {
        this.rawRgb = rawRgb;
    }

    /// <summary>Decodes the PLAYPAL lump from <paramref name="archive"/>.</summary>
    public static WadPaletteSet Load(WadArchive archive)
    {
        var data = archive.GetLumpBytes("PLAYPAL");

        if (data.Length < BytesPerPalette)
            throw new InvalidDataException($"PLAYPAL lump too short ({data.Length} bytes).");

        var fullSize = PaletteCount * BytesPerPalette;
        var buffer = new byte[fullSize];
        var availablePalettes = Math.Min(PaletteCount, data.Length / BytesPerPalette);
        data[..(availablePalettes * BytesPerPalette)].CopyTo(buffer);

        for (var p = availablePalettes; p < PaletteCount; p++)
            buffer.AsSpan(0, BytesPerPalette).CopyTo(buffer.AsSpan(p * BytesPerPalette, BytesPerPalette));

        return new(buffer);
    }

    /// <summary>Gets the gamma-corrected RGB triplet for <paramref name="paletteIndex"/> and <paramref name="colorIndex"/>.</summary>
    public Vec4u8 GetRgba(int paletteIndex, int colorIndex, int gammaLevel)
    {
        var p = Math.Clamp(paletteIndex, 0, PaletteCount - 1);
        var g = Math.Clamp(gammaLevel, 0, GammaLevels - 1);
        var off = p * BytesPerPalette + (colorIndex & 0xFF) * 3;
        var lut = GammaTables[g];
        return new(lut[rawRgb[off]], lut[rawRgb[off + 1]], lut[rawRgb[off + 2]], 255);
    }

    /// <summary>Builds a 256 x 70 RGBA8 LUT covering all 14 palettes across all 5 gamma levels.</summary>
    public byte[] BuildGpuPaletteTable()
    {
        var output = new byte[ColorsPerPalette * PaletteCount * GammaLevels * 4];

        for (var g = 0; g < GammaLevels; g++)
        {
            var lut = GammaTables[g];

            for (var p = 0; p < PaletteCount; p++)
            {
                var row = g * PaletteCount + p;
                var srcBase = p * BytesPerPalette;
                var dstBase = row * ColorsPerPalette * 4;

                for (var c = 0; c < ColorsPerPalette; c++)
                {
                    var s = srcBase + c * 3;
                    var d = dstBase + c * 4;
                    output[d] = lut[rawRgb[s]];
                    output[d + 1] = lut[rawRgb[s + 1]];
                    output[d + 2] = lut[rawRgb[s + 2]];
                    output[d + 3] = 255;
                }
            }
        }

        return output;
    }

    private static byte[][] BuildGammaTables()
    {
        var tables = new byte[GammaLevels][];
        ReadOnlySpan<double> exponents = [1.0, 0.85, 0.72, 0.60, 0.48];

        for (var g = 0; g < GammaLevels; g++)
        {
            var table = new byte[ColorsPerPalette];
            var exp = exponents[g];

            for (var i = 0; i < ColorsPerPalette; i++)
            {
                if (g == 0)
                    table[i] = (byte)i;
                else table[i] = (byte)Math.Clamp((int)Math.Round(Math.Pow(i / 255.0, exp) * 255.0), 0, 255);
            }

            tables[g] = table;
        }

        return tables;
    }
}

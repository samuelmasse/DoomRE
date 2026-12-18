namespace DoomRE;

/// <summary>Decoded 34-level COLORMAP light lookup table plus multiplayer uniform translation tables.</summary>
public class WadColormap
{
    public const int LightMapCount = 32;
    public const int InverseMapIndex = 32;
    public const int TotalMapCount = 34;
    public const int MapSize = 256;
    public const int PlayerTranslationCount = 4;

    private readonly byte[] data;
    private readonly byte[][] playerTranslations;

    /// <summary>Gets the number of 256-byte colormaps loaded.</summary>
    public int Count => data.Length / MapSize;

    private WadColormap(byte[] data, byte[][] playerTranslations)
    {
        this.data = data;
        this.playerTranslations = playerTranslations;
    }

    /// <summary>Loads COLORMAP from <paramref name="archive"/> and builds player color remaps.</summary>
    public static WadColormap Load(WadArchive archive)
    {
        var raw = archive.GetLumpBytes("COLORMAP");

        if (raw.Length < (InverseMapIndex + 1) * MapSize)
            throw new InvalidDataException($"COLORMAP lump too short ({raw.Length} bytes).");

        var buffer = new byte[TotalMapCount * MapSize];
        var copyLen = Math.Min(buffer.Length, raw.Length);
        raw[..copyLen].CopyTo(buffer);
        return new(buffer, BuildPlayerTranslations());
    }

    /// <summary>Returns the 256-byte translation table for colormap <paramref name="mapIndex"/>.</summary>
    public ReadOnlySpan<byte> GetMap(int mapIndex)
    {
        var clamped = Math.Clamp(mapIndex, 0, TotalMapCount - 1);
        return data.AsSpan(clamped * MapSize, MapSize);
    }

    /// <summary>Returns the 256-byte palette remap for player color slot 0..3.</summary>
    public ReadOnlySpan<byte> GetPlayerTranslation(int colorSlot) =>
        playerTranslations[colorSlot & 3];

    private static byte[][] BuildPlayerTranslations()
    {
        var tables = new byte[PlayerTranslationCount][];

        for (var p = 0; p < PlayerTranslationCount; p++)
        {
            var table = new byte[MapSize];

            for (var i = 0; i < MapSize; i++)
                table[i] = (byte)i;

            if (p > 0)
            {
                var targetBase = p switch
                {
                    1 => 0x60,
                    2 => 0x40,
                    _ => 0x20,
                };

                for (var i = 0x70; i < 0x80; i++)
                    table[i] = (byte)(targetBase + (i - 0x70));
            }

            tables[p] = table;
        }

        return tables;
    }
}

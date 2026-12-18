namespace DoomRE;

/// <summary>Canonical RIFF/WAVE header writer for virtual PCM streams consumed by <c>AlvorKit.Audio</c>.</summary>
public static class WavCodec
{
    public const int HeaderBytes = 44;

    /// <summary>Writes a 44-byte canonical PCM RIFF/WAVE header into <paramref name="dest"/>.</summary>
    public static void WriteHeader(Span<byte> dest, int sampleRate, int channels, int bitsPerSample, int dataByteCount)
    {
        var blockAlign = (ushort)(channels * (bitsPerSample / 8));
        var byteRate = sampleRate * blockAlign;

        dest[0] = (byte)'R';
        dest[1] = (byte)'I';
        dest[2] = (byte)'F';
        dest[3] = (byte)'F';
        BinaryPrimitives.WriteInt32LittleEndian(dest[4..8], 36 + dataByteCount);
        dest[8] = (byte)'W';
        dest[9] = (byte)'A';
        dest[10] = (byte)'V';
        dest[11] = (byte)'E';

        dest[12] = (byte)'f';
        dest[13] = (byte)'m';
        dest[14] = (byte)'t';
        dest[15] = (byte)' ';
        BinaryPrimitives.WriteInt32LittleEndian(dest[16..20], 16);
        BinaryPrimitives.WriteUInt16LittleEndian(dest[20..22], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dest[22..24], (ushort)channels);
        BinaryPrimitives.WriteInt32LittleEndian(dest[24..28], sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(dest[28..32], byteRate);
        BinaryPrimitives.WriteUInt16LittleEndian(dest[32..34], blockAlign);
        BinaryPrimitives.WriteUInt16LittleEndian(dest[34..36], (ushort)bitsPerSample);

        dest[36] = (byte)'d';
        dest[37] = (byte)'a';
        dest[38] = (byte)'t';
        dest[39] = (byte)'a';
        BinaryPrimitives.WriteInt32LittleEndian(dest[40..44], dataByteCount);
    }
}

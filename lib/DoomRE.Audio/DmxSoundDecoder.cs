namespace DoomRE;

/// <summary>Decodes DOOM DMX sound lumps (<c>DS*</c>) honoring real header sample rates and stripping 16-byte pads.</summary>
public static class DmxSoundDecoder
{
    private const int HeaderSize = 8;
    private const int PadSamples = 16;

    /// <summary>Attempts to decode raw DMX lump bytes into a 16-bit mono RIFF/WAVE buffer.</summary>
    public static bool TryDecode(ReadOnlySpan<byte> lumpBytes, out DecodedDmxSound decoded)
    {
        if (lumpBytes.Length < HeaderSize)
        {
            decoded = default;
            return false;
        }

        var format = BinaryPrimitives.ReadUInt16LittleEndian(lumpBytes[0..2]);
        var sampleRate = (int)BinaryPrimitives.ReadUInt16LittleEndian(lumpBytes[2..4]);
        var sampleCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(lumpBytes[4..8]);

        if (format != 3 || sampleRate < 4000 || sampleCount <= 0)
        {
            decoded = default;
            return false;
        }

        var available = Math.Min(sampleCount, lumpBytes.Length - HeaderSize);
        var start = available > PadSamples * 2 ? HeaderSize + PadSamples : HeaderSize;
        var count = available > PadSamples * 2 ? available - PadSamples * 2 : available;

        if (count <= 0)
        {
            decoded = default;
            return false;
        }

        var dataBytes = count * 2;
        var wav = new byte[WavCodec.HeaderBytes + dataBytes];
        WavCodec.WriteHeader(wav, sampleRate, 1, 16, dataBytes);
        var dst = wav.AsSpan(WavCodec.HeaderBytes);

        for (var i = 0; i < count; i++)
        {
            var sample16 = (short)((lumpBytes[start + i] - 128) << 8);
            BinaryPrimitives.WriteInt16LittleEndian(dst.Slice(i * 2, 2), sample16);
        }

        decoded = new(wav, sampleRate, count);
        return true;
    }
}

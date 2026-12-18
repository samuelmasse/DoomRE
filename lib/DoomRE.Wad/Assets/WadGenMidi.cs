namespace DoomRE;

/// <summary>Decoded GENMIDI lump (128 melodic instruments + 47 percussion instruments for OPL2 FM synthesis).</summary>
public class WadGenMidi(WadGenMidiInstrument[] instruments)
{
    public const int InstrumentCount = 175;
    private const int HeaderLength = 8;
    private const int RecordSize = 36;
    private const int NameSize = 32;

    /// <summary>Gets the number of instruments loaded (175 for standard GENMIDI).</summary>
    public int Count => instruments.Length;

    /// <summary>Gets instrument <paramref name="index"/> (0..127 melodic, 128..174 percussion notes 35..81).</summary>
    public WadGenMidiInstrument GetInstrument(int index) => instruments[index];

    /// <summary>Parses the GENMIDI lump from <paramref name="archive"/>.</summary>
    public static WadGenMidi? TryLoad(WadArchive archive)
    {
        var lump = archive.FindLump("GENMIDI");

        if (lump < 0)
            return null;

        var data = archive.GetBytes(lump);
        var minSize = HeaderLength + InstrumentCount * (RecordSize + NameSize);

        if (data.Length < minSize)
            return null;

        var result = new WadGenMidiInstrument[InstrumentCount];
        var namesOffset = HeaderLength + InstrumentCount * RecordSize;

        for (var i = 0; i < InstrumentCount; i++)
        {
            var off = HeaderLength + i * RecordSize;
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off, 2));
            var fineTuning = data[off + 2];
            var fixedNote = data[off + 3];
            var v0 = ReadVoice(data.Slice(off + 4, 16));
            var v1 = ReadVoice(data.Slice(off + 20, 16));
            var name = ReadNullString(data.Slice(namesOffset + i * NameSize, NameSize));
            result[i] = new(flags, fineTuning, fixedNote, v0, v1, name);
        }

        return new(result);
    }

    private static WadGenMidiVoice ReadVoice(ReadOnlySpan<byte> s) => new(
        s[0],
        s[1],
        s[2],
        s[3],
        s[4],
        s[5],
        s[6],
        s[7],
        s[8],
        s[9],
        s[10],
        s[11],
        s[12],
        BinaryPrimitives.ReadInt16LittleEndian(s[14..16]));

    private static string ReadNullString(ReadOnlySpan<byte> raw)
    {
        var len = raw.IndexOf((byte)0);
        return Encoding.ASCII.GetString(len < 0 ? raw : raw[..len]).Trim();
    }
}

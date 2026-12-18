namespace DoomRE;

/// <summary>Parses DOOM <c>MUS\x1a</c> lumps and standard SMF MIDI (<c>MThd</c>) lumps into timed <see cref="MusSong"/> streams.</summary>
public static class MusEventParser
{
    public const int MusTicksPerSecond = 140;

    /// <summary>Attempts to parse a DOOM MUS or standard MIDI lump into a <see cref="MusSong"/>.</summary>
    public static bool TryParse(ReadOnlySpan<byte> data, out MusSong song)
    {
        if (data.Length >= 16 && data[0] == (byte)'M' && data[1] == (byte)'U' && data[2] == (byte)'S' && data[3] == 0x1A)
            return TryParseMus(data, out song);

        if (data.Length >= 14 && data[0] == (byte)'M' && data[1] == (byte)'T' && data[2] == (byte)'h' && data[3] == (byte)'d')
            return TryParseMidi(data, out song);

        song = default;
        return false;
    }

    private static bool TryParseMus(ReadOnlySpan<byte> data, out MusSong song)
    {
        var scoreLen = BinaryPrimitives.ReadUInt16LittleEndian(data[4..6]);
        var scoreStart = BinaryPrimitives.ReadUInt16LittleEndian(data[6..8]);

        if (scoreStart >= data.Length)
        {
            song = default;
            return false;
        }

        var end = Math.Min(data.Length, scoreStart + Math.Max(scoreLen, data.Length - scoreStart));
        var pos = (int)scoreStart;
        var tick = 0;
        var channelVolume = new byte[16];
        channelVolume.AsSpan().Fill(127);
        var events = new List<MusEvent>(1024);

        while (pos < end)
        {
            var desc = data[pos++];
            var last = (desc & 0x80) != 0;
            var kind = (MusEventKind)((desc >> 4) & 0x07);
            var ch = (byte)(desc & 0x0F);

            if (!ReadMusPayload(data, end, ref pos, tick, kind, ch, channelVolume, events))
                break;

            if (last)
                tick += ReadVarLen(data, end, ref pos);
        }

        song = new([.. events], Math.Max(tick, MusTicksPerSecond), MusTicksPerSecond);
        return events.Count > 0;
    }

    private static bool ReadMusPayload(
        ReadOnlySpan<byte> data,
        int end,
        ref int pos,
        int tick,
        MusEventKind kind,
        byte ch,
        byte[] channelVolume,
        List<MusEvent> events)
    {
        if (kind == MusEventKind.ScoreEnd)
        {
            events.Add(new(tick, MusEventKind.ScoreEnd, ch, 0, 0));
            return false;
        }

        if (kind == MusEventKind.Controller)
        {
            if (pos + 1 >= end)
                return false;

            events.Add(new(tick, kind, ch, (byte)(data[pos++] & 0x7F), (byte)(data[pos++] & 0x7F)));
            return true;
        }

        if (pos >= end)
            return false;

        if (kind == MusEventKind.NoteOn)
        {
            var noteByte = data[pos++];

            if ((noteByte & 0x80) != 0 && pos < end)
                channelVolume[ch] = (byte)(data[pos++] & 0x7F);

            events.Add(new(tick, kind, ch, (byte)(noteByte & 0x7F), channelVolume[ch]));
            return true;
        }

        if (kind is MusEventKind.NoteOff or MusEventKind.SystemEvent)
        {
            events.Add(new(tick, kind, ch, (byte)(data[pos++] & 0x7F), 0));
            return true;
        }

        if (kind == MusEventKind.PitchWheel)
        {
            events.Add(new(tick, kind, ch, data[pos++], 0));
            return true;
        }

        return false;
    }

    private static bool TryParseMidi(ReadOnlySpan<byte> data, out MusSong song)
    {
        var division = BinaryPrimitives.ReadUInt16BigEndian(data[12..14]);
        var ppq = Math.Max(1, division & 0x7FFF);
        var events = new List<MusEvent>(1024);
        var tempoUs = 500000;
        var pos = 8 + BinaryPrimitives.ReadInt32BigEndian(data[4..8]);

        while (pos + 8 <= data.Length)
        {
            var chunkLen = BinaryPrimitives.ReadInt32BigEndian(data.Slice(pos + 4, 4));
            var trackEnd = Math.Min(data.Length, pos + 8 + chunkLen);

            if (data[pos] == 'M' && data[pos + 1] == 'T' && data[pos + 2] == 'r' && data[pos + 3] == 'k')
                ParseMidiTrack(data, pos + 8, trackEnd, ppq, ref tempoUs, events);

            pos = trackEnd;
        }

        events.Sort(static (a, b) => a.Tick.CompareTo(b.Tick));
        var total = events.Count > 0 ? events[^1].Tick + 70 : MusTicksPerSecond;
        song = new([.. events], total, MusTicksPerSecond);
        return events.Count > 0;
    }

    private static void ParseMidiTrack(
        ReadOnlySpan<byte> data,
        int pos,
        int end,
        int ppq,
        ref int tempoUs,
        List<MusEvent> events)
    {
        var rawTicks = 0L;
        byte status = 0;

        while (pos < end)
        {
            rawTicks += ReadVarLen(data, end, ref pos);

            if (pos >= end)
                break;

            if ((data[pos] & 0x80) != 0)
                status = data[pos++];

            var musTick = (int)((rawTicks * tempoUs * MusTicksPerSecond) / (1_000_000L * ppq));

            if (!ParseMidiMessage(data, end, ref pos, status, musTick, ref tempoUs, events))
                break;
        }
    }

    private static bool ParseMidiMessage(
        ReadOnlySpan<byte> data,
        int end,
        ref int pos,
        byte status,
        int musTick,
        ref int tempoUs,
        List<MusEvent> events)
    {
        if (status == 0xFF)
        {
            if (pos >= end)
                return false;

            var meta = data[pos++];
            var len = ReadVarLen(data, end, ref pos);

            if (meta == 0x51 && len == 3 && pos + 3 <= end)
                tempoUs = (data[pos] << 16) | (data[pos + 1] << 8) | data[pos + 2];

            pos = Math.Min(end, pos + len);
            return true;
        }

        if (status is 0xF0 or 0xF7)
        {
            var len = ReadVarLen(data, end, ref pos);
            pos = Math.Min(end, pos + len);
            return true;
        }

        return ParseMidiChannelEvent(data, end, ref pos, status, musTick, events);
    }

    private static bool ParseMidiChannelEvent(
        ReadOnlySpan<byte> data,
        int end,
        ref int pos,
        byte status,
        int musTick,
        List<MusEvent> events)
    {
        var cmd = status & 0xF0;
        var ch = MapMidiChannel((byte)(status & 0x0F));

        if (cmd == 0x80 && pos + 1 < end)
        {
            events.Add(new(musTick, MusEventKind.NoteOff, ch, (byte)(data[pos] & 0x7F), 0));
            pos += 2;
            return true;
        }

        if (cmd == 0x90 && pos + 1 < end)
        {
            var n = (byte)(data[pos] & 0x7F);
            var v = (byte)(data[pos + 1] & 0x7F);
            events.Add(new(musTick, v == 0 ? MusEventKind.NoteOff : MusEventKind.NoteOn, ch, n, v));
            pos += 2;
            return true;
        }

        if (cmd == 0xB0 && pos + 1 < end)
        {
            var c = MapMidiController(data[pos]);

            if (c > 0)
                events.Add(new(musTick, MusEventKind.Controller, ch, c, data[pos + 1]));

            pos += 2;
            return true;
        }

        if (cmd == 0xC0 && pos < end)
        {
            events.Add(new(musTick, MusEventKind.Controller, ch, 0, data[pos++]));
            return true;
        }

        if (cmd == 0xE0 && pos + 1 < end)
        {
            var bend = ((data[pos + 1] & 0x7F) << 7) | (data[pos] & 0x7F);
            events.Add(new(musTick, MusEventKind.PitchWheel, ch, (byte)(bend >> 6), 0));
            pos += 2;
            return true;
        }

        if (cmd is 0xA0 or 0xD0)
        {
            pos += cmd == 0xD0 ? 1 : 2;
            return true;
        }

        return false;
    }

    private static byte MapMidiChannel(byte midiCh) => midiCh == 9 ? (byte)15 : midiCh == 15 ? (byte)9 : midiCh;

    private static byte MapMidiController(byte midiCtrl) => midiCtrl switch
    {
        7 => 3,
        10 => 4,
        11 => 5,
        64 => 8,
        _ => 0,
    };

    private static int ReadVarLen(ReadOnlySpan<byte> data, int end, ref int pos)
    {
        var value = 0;

        while (pos < end)
        {
            var b = data[pos++];
            value = (value << 7) | (b & 0x7F);

            if ((b & 0x80) == 0)
                break;
        }

        return value;
    }
}

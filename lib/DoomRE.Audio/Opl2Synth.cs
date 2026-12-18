namespace DoomRE;

/// <summary>18-voice DMX-accurate OPL2 FM music synthesizer (<c>i_oplmusic.c</c>) running at native 49,716 Hz.</summary>
public class Opl2Synth
{
    public const int DefaultSampleRate = Opl2Channel.HardwareSampleRate;

    private readonly WadGenMidi genMidi;
    private readonly MusSong song;
    private readonly Opl2VoiceBank voices = new();
    private readonly int totalFrames;
    private SynthState state;

    /// <summary>Gets the native YM3812 output sample rate (49,716 Hz).</summary>
    public int SampleRate => DefaultSampleRate;
    /// <summary>Gets the total stereo PCM frame length of one song loop.</summary>
    public int TotalFrames => totalFrames;

    /// <summary>Creates a DMX-accurate OPL2 synthesizer for <paramref name="song"/> using <paramref name="genMidi"/>.</summary>
    public Opl2Synth(WadGenMidi genMidi, MusSong song)
    {
        this.genMidi = genMidi;
        this.song = song;
        totalFrames = Math.Max(DefaultSampleRate, (int)((long)song.TotalTicks * DefaultSampleRate / Math.Max(1, song.TicksPerSecond)));
        Reset();
    }

    /// <summary>Resets song position, hardware channels, and MIDI channel controllers to tick 0.</summary>
    public void Reset()
    {
        voices.Reset();
        state = default;
    }

    /// <summary>Synthesizes interleaved 16-bit stereo PCM frames at 49,716 Hz into <paramref name="pcmBytes"/>.</summary>
    public int RenderFrames(Span<byte> pcmBytes)
    {
        var frames = pcmBytes.Length / 4;
        var samplesPerTick = (double)DefaultSampleRate / Math.Max(1, song.TicksPerSecond);

        for (var i = 0; i < frames; i++)
        {
            ProcessEventsUpTo((int)(state.FrameIndex / samplesPerTick));
            var egClock = state.EgClock++;
            var amPhase = (int)((egClock >> 6) % 210u);
            var amAtten = (amPhase < 105 ? amPhase : 210 - amPhase) >> 4;
            var vibStep = (int)((egClock >> 10) & 7u);

            var (left, right) = voices.MixSample(egClock, amAtten, vibStep);
            var outL = state.DcLeft.Filter(left * 0.22f);
            var outR = state.DcRight.Filter(right * 0.22f);
            var l16 = (short)(Math.Clamp(outL, -1f, 1f) * 32000f);
            var r16 = (short)(Math.Clamp(outR, -1f, 1f) * 32000f);
            BinaryPrimitives.WriteInt16LittleEndian(pcmBytes.Slice(i * 4, 2), l16);
            BinaryPrimitives.WriteInt16LittleEndian(pcmBytes.Slice(i * 4 + 2, 2), r16);
            state.FrameIndex++;
        }

        return frames;
    }

    private void ProcessEventsUpTo(int targetTick)
    {
        var evs = song.Events;

        while (state.EventIndex < evs.Length && evs[state.EventIndex].Tick <= targetTick)
        {
            ApplyEvent(evs[state.EventIndex]);
            state.EventIndex++;
        }
    }

    private void ApplyEvent(MusEvent ev)
    {
        var ch = (byte)(ev.Channel & 0x0F);

        switch (ev.Kind)
        {
            case MusEventKind.NoteOn:
                TriggerNote(ch, ev.Data1, ev.Data2);
                break;

            case MusEventKind.NoteOff:
                voices.ReleaseNote(ch, ev.Data1);
                break;

            case MusEventKind.PitchWheel:
                voices.MidiChannels[ch].Bend = (ev.Data1 - 128) / 2;
                voices.UpdateChannelPitch(ch);
                break;

            case MusEventKind.Controller:
                ApplyController(ch, ev.Data1, ev.Data2);
                break;

            case MusEventKind.SystemEvent:
                if (ev.Data1 is 10 or 11 or 14)
                    voices.ReleaseChannel(ch);

                break;
        }
    }

    private void ApplyController(byte ch, byte ctrl, byte val)
    {
        var channels = voices.MidiChannels;

        switch (ctrl)
        {
            case 0:
                channels[ch].Program = (byte)(val & 0x7F);
                break;
            case 3:
                channels[ch].Volume = val;
                voices.UpdateChannelVolume(ch);
                break;
            case 4:
                channels[ch].Pan = val;
                break;
            case 5:
                channels[ch].Expression = val;
                voices.UpdateChannelVolume(ch);
                break;
            case 8:
                channels[ch].SustainPedal = val >= 64;

                if (!channels[ch].SustainPedal)
                    voices.ReleaseSustained(ch);

                break;
        }
    }

    private void TriggerNote(byte ch, byte note, byte velocity)
    {
        if (ch == 15 && (note < 35 || note > 81))
            return;

        var instIdx = ch == 15
            ? 128 + (note - 35)
            : Math.Clamp((int)voices.MidiChannels[ch].Program, 0, 127);
        var inst = genMidi.GetInstrument(instIdx);
        var fixedPitch = (inst.Flags & WadGenMidiInstrument.FlagFixedPitch) != 0;
        var baseKey = fixedPitch ? inst.FixedNote : ch == 15 ? 60 : note;

        voices.StartVoice(ch, note, baseKey, velocity, inst.Voice0, 0, fixedPitch);

        if ((inst.Flags & WadGenMidiInstrument.FlagDoubleVoice) != 0)
        {
            var detune = (inst.FineTuning - 128) / 2;
            voices.StartVoice(ch, note, baseKey, velocity, inst.Voice1, detune, fixedPitch);
        }
    }

    private struct SynthState
    {
        public int FrameIndex;
        public int EventIndex;
        public uint EgClock;
        public DcBlocker DcLeft;
        public DcBlocker DcRight;
    }

    private struct DcBlocker
    {
        private float prevX;
        private float prevY;

        public float Filter(float x)
        {
            var y = x - prevX + 0.995f * prevY;
            prevX = x;
            prevY = y;
            return y;
        }
    }
}

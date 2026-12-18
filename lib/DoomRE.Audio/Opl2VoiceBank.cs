namespace DoomRE;

/// <summary>Manages the 18 YM3812 hardware voices, DMX pitch/volume curves, and stereo sample mixing.</summary>
internal class Opl2VoiceBank
{
    private const int VoiceCount = 18;
    private const int ChannelCount = 16;

    // Exact DMX logarithmic volume mapping curve (0..127 MIDI velocity*volume -> 0..127 OPL scale).
    private static readonly byte[] VolumeTable =
    [
        0, 1, 3, 5, 6, 8, 10, 11,
        13, 14, 16, 17, 19, 20, 22, 23,
        25, 26, 27, 29, 30, 32, 33, 34,
        36, 37, 39, 41, 43, 45, 47, 49,
        50, 52, 54, 55, 57, 59, 60, 61,
        63, 64, 66, 67, 68, 69, 71, 72,
        73, 74, 75, 76, 77, 79, 80, 81,
        82, 83, 84, 84, 85, 86, 87, 88,
        89, 90, 91, 92, 92, 93, 94, 95,
        96, 96, 97, 98, 99, 99, 100, 101,
        101, 102, 103, 103, 104, 105, 105, 106,
        107, 107, 108, 109, 109, 110, 110, 111,
        112, 112, 113, 113, 114, 114, 115, 115,
        116, 117, 117, 118, 118, 119, 119, 120,
        120, 121, 121, 122, 122, 123, 123, 123,
        124, 124, 125, 125, 126, 126, 127, 127,
    ];

    private readonly Opl2Channel[] hwChannels = new Opl2Channel[VoiceCount];
    private readonly VoiceBinding[] bindings = new VoiceBinding[VoiceCount];
    private readonly VoiceToneMeta[] tones = new VoiceToneMeta[VoiceCount];
    private readonly MidiChannelState[] midiChannels = new MidiChannelState[ChannelCount];
    private int voiceAge;

    internal MidiChannelState[] MidiChannels => midiChannels;

    internal void Reset()
    {
        hwChannels.AsSpan().Clear();
        bindings.AsSpan().Clear();
        tones.AsSpan().Clear();

        for (var i = 0; i < ChannelCount; i++)
        {
            midiChannels[i] = new()
            {
                Program = 0,
                Volume = 100,
                Expression = 127,
                Pan = 64,
                Bend = 0,
            };
        }

        voiceAge = 0;
    }

    internal (float Left, float Right) MixSample(uint egClock, int amAtten, int vibStep)
    {
        var left = 0f;
        var right = 0f;

        for (var v = 0; v < VoiceCount; v++)
        {
            if (!bindings[v].Active)
                continue;

            var raw = hwChannels[v].Sample(egClock, amAtten, vibStep);

            if (!hwChannels[v].IsAudible)
            {
                bindings[v].Active = false;
                continue;
            }

            var sample = raw * (1f / 4096f);
            var pan = midiChannels[bindings[v].Channel].Pan / 127f;
            left += sample * (1f - pan * 0.4f);
            right += sample * (0.6f + pan * 0.4f);
        }

        return (left, right);
    }

    internal void StartVoice(
        byte ch,
        byte midiNote,
        int baseKey,
        byte velocity,
        WadGenMidiVoice patch,
        int detune,
        bool fixedPitch)
    {
        var slot = AllocateVoice();
        var note = baseKey + patch.BaseNoteOffset;

        while (note < 0)
            note += 12;

        while (note > 127)
            note -= 12;

        var bend = fixedPitch ? 0 : midiChannels[ch].Bend;
        var (fnum, block) = ComputeDmxPitch(note, bend + detune);
        var (carTl, modTl) = ComputeDmxLevels(ch, velocity, patch);

        hwChannels[slot].KeyOn(patch, fnum, block, carTl, modTl);
        bindings[slot] = new()
        {
            Active = true,
            Channel = ch,
            MidiNote = midiNote,
            FixedPitch = fixedPitch,
            Age = ++voiceAge,
        };
        tones[slot] = new()
        {
            ComputedNote = (byte)note,
            Velocity = velocity,
            Detune = (sbyte)Math.Clamp(detune, -127, 127),
            CarBaseTl = (byte)(patch.CarOutputLevel & 0x3F),
            ModBaseTl = (byte)(patch.ModOutputLevel & 0x3F),
        };
    }

    internal void ReleaseNote(byte ch, byte midiNote)
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            if (!bindings[i].Active || bindings[i].Channel != ch || bindings[i].MidiNote != midiNote)
                continue;

            if (midiChannels[ch].SustainPedal)
                bindings[i].SustainHeld = true;
            else
            {
                bindings[i].Released = true;
                hwChannels[i].KeyOff();
            }
        }
    }

    internal void ReleaseSustained(byte ch)
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            if (bindings[i].Active && bindings[i].Channel == ch && bindings[i].SustainHeld)
            {
                bindings[i].SustainHeld = false;
                bindings[i].Released = true;
                hwChannels[i].KeyOff();
            }
        }
    }

    internal void ReleaseChannel(byte ch)
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            if (bindings[i].Active && bindings[i].Channel == ch)
            {
                bindings[i].Released = true;
                hwChannels[i].KeyOff();
            }
        }
    }

    internal void UpdateChannelPitch(byte ch)
    {
        var bend = midiChannels[ch].Bend;

        for (var i = 0; i < VoiceCount; i++)
        {
            if (!bindings[i].Active || bindings[i].Channel != ch || bindings[i].FixedPitch)
                continue;

            var (fnum, block) = ComputeDmxPitch(tones[i].ComputedNote, bend + tones[i].Detune);
            hwChannels[i].SetPitch(fnum, block);
        }
    }

    internal void UpdateChannelVolume(byte ch)
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            if (!bindings[i].Active || bindings[i].Channel != ch)
                continue;

            var (carTl, modTl) = ComputeDmxLevelsFromBase(
                ch,
                tones[i].Velocity,
                tones[i].CarBaseTl,
                tones[i].ModBaseTl,
                hwChannels[i].Additive);
            hwChannels[i].SetAttenuation(carTl, modTl);
        }
    }

    private int AllocateVoice()
    {
        for (var i = 0; i < VoiceCount; i++)
        {
            if (!bindings[i].Active)
                return i;
        }

        var best = 0;
        var bestScore = int.MaxValue;

        for (var i = 0; i < VoiceCount; i++)
        {
            var score = bindings[i].Age - (bindings[i].Released ? 1_000_000 : 0);

            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    private (int CarTl, int ModTl) ComputeDmxLevels(byte ch, byte velocity, WadGenMidiVoice patch) =>
        ComputeDmxLevelsFromBase(
            ch,
            velocity,
            patch.CarOutputLevel & 0x3F,
            patch.ModOutputLevel & 0x3F,
            (patch.Feedback & 1) != 0);

    private (int CarTl, int ModTl) ComputeDmxLevelsFromBase(byte ch, byte velocity, int carBaseTl, int modBaseTl, bool additive)
    {
        var chVol = (midiChannels[ch].Volume * midiChannels[ch].Expression) / 127;
        var vel = Math.Clamp((int)velocity, 0, 127);
        var fullVol = (VolumeTable[Math.Clamp(chVol, 0, 127)] * VolumeTable[vel]) >> 7;
        var carLevel = 63 - carBaseTl;
        var scaledCar = (carLevel * fullVol) >> 7;
        var carTl = Math.Clamp(63 - scaledCar, 0, 63);

        if (!additive)
            return (carTl, modBaseTl);

        var modLevel = 63 - modBaseTl;
        var scaledMod = (modLevel * fullVol) >> 7;
        return (carTl, Math.Clamp(63 - scaledMod, 0, 63));
    }

    private static (int FNum, int Block) ComputeDmxPitch(int note, int bend32)
    {
        // DMX frequency_curve runs +1 octave above concert MIDI pitch so GENMIDI MULT=0 (0.5x) plays at 1.0x concert pitch.
        var midiNoteWithOffset = note + 12.0 + bend32 / 32.0;
        var hz = 440.0 * Math.Pow(2.0, (midiNoteWithOffset - 69.0) / 12.0);
        var block = 0;

        while (block < 7)
        {
            var fnumCandidate = hz * (1 << (20 - block)) / Opl2Channel.HardwareSampleRate;

            if (fnumCandidate < 1024.0)
                return ((int)Math.Clamp(Math.Round(fnumCandidate), 0, 1023), block);

            block++;
        }

        var topFnum = hz * (1 << (20 - 7)) / Opl2Channel.HardwareSampleRate;
        return ((int)Math.Clamp(Math.Round(topFnum), 0, 1023), 7);
    }

    internal struct MidiChannelState
    {
        internal byte Program;
        internal byte Volume;
        internal byte Expression;
        internal byte Pan;
        internal int Bend;
        internal bool SustainPedal;
    }

    private struct VoiceBinding
    {
        public bool Active;
        public bool Released;
        public bool SustainHeld;
        public bool FixedPitch;
        public byte Channel;
        public byte MidiNote;
        public int Age;
    }

    private struct VoiceToneMeta
    {
        public byte ComputedNote;
        public byte Velocity;
        public sbyte Detune;
        public byte CarBaseTl;
        public byte ModBaseTl;
    }
}

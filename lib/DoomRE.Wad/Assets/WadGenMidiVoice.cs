namespace DoomRE;

/// <summary>Single OPL2 operator/voice register block inside a GENMIDI instrument.</summary>
public readonly record struct WadGenMidiVoice(
    byte ModTremoloVibrato,
    byte ModAttackDecay,
    byte ModSustainRelease,
    byte ModWaveform,
    byte ModKeyScaleLevel,
    byte ModOutputLevel,
    byte Feedback,
    byte CarTremoloVibrato,
    byte CarAttackDecay,
    byte CarSustainRelease,
    byte CarWaveform,
    byte CarKeyScaleLevel,
    byte CarOutputLevel,
    short BaseNoteOffset);

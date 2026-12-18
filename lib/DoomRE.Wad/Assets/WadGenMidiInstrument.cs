namespace DoomRE;

/// <summary>Single General MIDI instrument definition from DOOM's GENMIDI lump.</summary>
public readonly record struct WadGenMidiInstrument(
    ushort Flags,
    byte FineTuning,
    byte FixedNote,
    WadGenMidiVoice Voice0,
    WadGenMidiVoice Voice1,
    string Name)
{
    public const ushort FlagFixedPitch = 0x0001;
    public const ushort FlagDoubleVoice = 0x0004;
}

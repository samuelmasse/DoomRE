namespace DoomRE;

/// <summary>Event kinds emitted by <see cref="MusEventParser"/> for OPL2 synthesis.</summary>
public enum MusEventKind : byte
{
    NoteOff = 0,
    NoteOn = 1,
    PitchWheel = 2,
    SystemEvent = 3,
    Controller = 4,
    ScoreEnd = 6,
}

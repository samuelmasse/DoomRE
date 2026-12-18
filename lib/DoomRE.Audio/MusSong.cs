namespace DoomRE;

/// <summary>Parsed MUS or SMF MIDI sequence normalized onto DOOM's 140 Hz tick clock.</summary>
public readonly record struct MusSong(MusEvent[] Events, int TotalTicks, int TicksPerSecond);

namespace DoomRE;

/// <summary>Single timed musical event at DOOM's 140 Hz MUS tick rate.</summary>
public readonly record struct MusEvent(
    int Tick,
    MusEventKind Kind,
    byte Channel,
    byte Data1,
    byte Data2);

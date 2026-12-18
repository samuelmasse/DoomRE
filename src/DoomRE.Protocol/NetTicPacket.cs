namespace DoomRE;

/// <summary>Lockstep input bundle carrying 1..12 consecutive <see cref="DoomTicCmd"/> packets from one player.</summary>
public readonly record struct NetTicBundle(
    byte PlayerSlot,
    int StartTic,
    int AckTic,
    DoomTicCmd[] Commands);

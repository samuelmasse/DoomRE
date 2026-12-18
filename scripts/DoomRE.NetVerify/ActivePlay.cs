namespace DoomRE;

/// <summary>Active World and Level scope handles for a loopback peer in <c>DoomRE.NetVerify</c>.</summary>
public readonly record struct ActivePlay(
    WorldScope World,
    LevelScope Level,
    WorldSession Session,
    WorldRandom Random,
    LevelSimulation Sim,
    LevelThinkerOrder Thinkers);

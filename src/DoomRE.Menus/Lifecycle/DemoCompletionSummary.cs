namespace DoomRE;

/// <summary>End-of-demo state snapshot passed to a bound demo completion callback.</summary>
public readonly record struct DemoCompletionSummary(
    bool Aborted,
    DoomGameState GameState,
    int Episode,
    int Map,
    int Tics,
    int Health,
    int Kills,
    int RngIndex);

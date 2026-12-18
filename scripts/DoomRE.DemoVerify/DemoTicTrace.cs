namespace DoomRE;

/// <summary>Per-tic deterministic simulation snapshot for vanilla DOOM v1.9 demo verification.</summary>
public readonly record struct DemoTicTrace(
    int Tic,
    int GameState,
    int Episode,
    int Map,
    int LevelTime,
    int X,
    int Y,
    int Z,
    uint Angle,
    int MomX,
    int MomY,
    int Health,
    int Kills,
    int RngIndex);

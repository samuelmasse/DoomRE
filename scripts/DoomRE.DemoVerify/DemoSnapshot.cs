namespace DoomRE;

/// <summary>Deterministic simulation snapshot captured for save/load verification.</summary>
public readonly record struct DemoSnapshot(int Tics, Vec3i Pos, uint Angle, int Health, int Bullets, int Kills, int RngIdx);

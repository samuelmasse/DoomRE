namespace DoomRE;

/// <summary>Player position, ammo, and RNG snapshot compared across peers in <c>DoomRE.NetVerify</c>.</summary>
public readonly record struct NetWorldSnap(Vec3i P0Pos, Vec3i P1Pos, int P0Bullets, int P1Bullets, int RngIdx);

namespace DoomRE;

/// <summary>Client request to join a hosted multiplayer lobby.</summary>
public readonly record struct NetJoinRequest(uint ClientNonce, byte RequestedMission);

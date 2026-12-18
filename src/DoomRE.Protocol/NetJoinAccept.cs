namespace DoomRE;

/// <summary>Host assignment of a player slot (1..3) to a joining client.</summary>
public readonly record struct NetJoinAccept(byte AssignedSlot, byte PlayerCount, byte LocalSkill);

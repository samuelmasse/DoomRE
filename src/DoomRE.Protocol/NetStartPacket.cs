namespace DoomRE;

/// <summary>Synchronized session start broadcast by the host once all players have joined.</summary>
public readonly record struct NetStartPacket(
    byte PlayerCount,
    byte Skill,
    byte Episode,
    byte Map,
    byte Deathmatch,
    byte RuleFlags)
{
    public const byte FlagNoMonsters = 1;
    public const byte FlagFastMonsters = 2;
    public const byte FlagRespawnMonsters = 4;
}

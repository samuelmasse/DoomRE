namespace DoomRE;

/// <summary>Difficulty and multiplayer rule flags for a session.</summary>
public struct WorldSessionRules
{
    public DoomSkill Skill;
    public bool NoMonsters;
    public bool FastMonsters;
    public bool RespawnMonsters;
    public int Deathmatch;
    public bool IsNetGame;
    public bool IsDemoPlayback;
    public bool IsDemoRecording;
}

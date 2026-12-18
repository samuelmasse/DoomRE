namespace DoomRE;

/// <summary>Per-player intermission tally record matching <c>wbplayerstruct_t</c>.</summary>
public struct WorldIntermissionPlayer
{
    /// <summary>Whether this player participated in the completed level.</summary>
    public bool InGame;
    /// <summary>Kills scored by this player.</summary>
    public int Kills;
    /// <summary>Items collected by this player.</summary>
    public int Items;
    /// <summary>Secrets discovered by this player.</summary>
    public int Secrets;
    /// <summary>Completion time in tics.</summary>
    public int TimeTics;
}

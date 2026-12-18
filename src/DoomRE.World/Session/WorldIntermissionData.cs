namespace DoomRE;

/// <summary>Intermission transition snapshot matching <c>wbstartstruct_t</c>.</summary>
public class WorldIntermissionData
{
    private readonly WorldIntermissionPlayer[] players = new WorldIntermissionPlayer[WorldSession.MaxPlayers];
    private WorldIntermissionSummary summary;

    /// <summary>Gets the 4-player intermission tally array.</summary>
    public Span<WorldIntermissionPlayer> Players => players;
    /// <summary>Gets mutable access to the completed level summary.</summary>
    public ref WorldIntermissionSummary Summary => ref summary;
}

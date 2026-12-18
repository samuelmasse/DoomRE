namespace DoomRE;

/// <summary>Grouped session state for <see cref="WorldSession"/>.</summary>
public struct WorldSessionState
{
    public int Episode;
    public int Map;
    public DoomGameState GameState;
    public DoomGameAction PendingAction;
    public bool IsPaused;
    public WorldSessionRules Rules;
    public WorldSessionTotals Totals;
}

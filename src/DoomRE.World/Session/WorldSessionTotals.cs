namespace DoomRE;

/// <summary>Map totals and live player-view routing for a session.</summary>
public struct WorldSessionTotals
{
    public int ConsolePlayer;
    public int DisplayPlayer;
    public int GameTic;
    public int TotalKills;
    public int TotalItems;
    public int TotalSecrets;
    public bool SecretExit;
}

namespace DoomRE;

/// <summary>Vanilla DOOM v1.9 end-of-demo verification checkpoint.</summary>
public readonly record struct DemoGoldenExpectation(
    int Tics,
    int MapsCleared,
    int GameState,
    int Episode,
    int Map,
    int LevelTime,
    int X,
    int Y,
    int Z,
    uint Angle,
    int Health,
    int Kills,
    int RngIndex)
{
    /// <summary>Returns whether <paramref name="result"/> matches this vanilla DOOM v1.9 checkpoint bit-for-bit.</summary>
    public bool Matches(DemoCampaignResult result)
    {
        var f = result.FinalTrace;
        return result.Tics == Tics
            && result.MapsCleared == MapsCleared
            && f.GameState == GameState
            && f.Episode == Episode
            && f.Map == Map
            && f.LevelTime == LevelTime
            && f.X == X
            && f.Y == Y
            && f.Z == Z
            && f.Angle == Angle
            && f.Health == Health
            && f.Kills == Kills
            && f.RngIndex == RngIndex;
    }
}

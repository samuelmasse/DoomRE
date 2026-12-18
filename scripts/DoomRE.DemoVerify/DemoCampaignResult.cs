namespace DoomRE;

/// <summary>Summary of a headless single-level or multi-level demo playback run.</summary>
public readonly record struct DemoCampaignResult(
    int Tics,
    int MapsCleared,
    int FinalesEntered,
    IReadOnlyList<string> VisitedMaps,
    DemoTicTrace FinalTrace);

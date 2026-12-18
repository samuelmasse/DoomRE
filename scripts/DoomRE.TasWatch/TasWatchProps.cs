namespace DoomRE;

/// <summary>Data and callbacks passed to <see cref="TasWatchMenu"/>.</summary>
public record TasWatchProps(
    IReadOnlyList<TasWatchRow> Rows,
    float SelectedSpeed,
    string TasDirectory,
    Func<string> GetBanner,
    bool HighlightBanner,
    Action<float> SelectSpeed,
    Action<TasEntry> WatchTas,
    Action DownloadMissing,
    bool HasMissingDownloads,
    Action Quit);

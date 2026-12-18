namespace DoomRE;

/// <summary>Persistent <see cref="AppScope"/> session state remembered between TAS playback runs.</summary>
[App]
public class TasWatchSession(AppLaunchOptions options)
{
    private float selectedSpeed = Math.Clamp(options.DemoSpeed, 1, 64);
    private string banner = "Pick a full-game TAS below to watch to completion.";
    private bool bannerIsCompletion;
    private TasEntry? activeTas;

    /// <summary>Gets or sets the active playback speed multiplier (1x..64x).</summary>
    public ref float SelectedSpeed => ref selectedSpeed;
    /// <summary>Gets the status or completion summary displayed on the picker screen.</summary>
    public string Banner => banner;
    /// <summary>Gets whether <see cref="Banner"/> describes a completed or stopped TAS run.</summary>
    public bool BannerIsCompletion => bannerIsCompletion;
    /// <summary>Gets the TAS currently playing, if any.</summary>
    public TasEntry? ActiveTas => activeTas;

    /// <summary>Records the TAS currently starting playback.</summary>
    public void BeginRun(TasEntry entry) => activeTas = entry;

    /// <summary>Updates the picker banner with an informational or error status.</summary>
    public void SetInfo(string message)
    {
        banner = message;
        bannerIsCompletion = false;
    }

    /// <summary>Formats and records the completion summary when a TAS finishes or is stopped early.</summary>
    public void CompleteRun(DemoCompletionSummary summary, DoomGameMode mode)
    {
        var label = activeTas?.Title ?? "TAS Demo";
        var mapTag = mode == DoomGameMode.Commercial ? $"MAP{summary.Map:00}" : $"E{summary.Episode}M{summary.Map}";

        if (summary.Aborted)
            banner = $"Stopped early: {label} ({mapTag}, {summary.Tics:N0} tics). Pick another TAS below.";
        else
        {
            var matched = activeTas is { ExpectedTics: > 0 }
                && summary.Tics == activeTas.ExpectedTics
                && summary.RngIndex == activeTas.ExpectedRng;
            var syncTag = matched ? " | vanilla v1.9 match" : "";
            banner = $"Completed: {label} - {mapTag} {summary.GameState} | {summary.Tics:N0} tics | " +
                $"HP {summary.Health} | RNG {summary.RngIndex}{syncTag}. Pick another TAS below.";
        }

        bannerIsCompletion = true;
        activeTas = null;
    }
}

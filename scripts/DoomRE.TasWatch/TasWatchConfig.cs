namespace DoomRE;

/// <summary>Application-scope TAS directory override for <c>DoomRE.TasWatch</c>.</summary>
[App]
public record TasWatchConfig
{
    /// <summary>Gets an optional directory containing cached DSDA <c>.lmp</c> TAS demo files.</summary>
    [ConfigOption("Directory containing cached DSDA .lmp TAS demos (defaults to out/tas).")]
    public string? TasDir { get; init; }
}

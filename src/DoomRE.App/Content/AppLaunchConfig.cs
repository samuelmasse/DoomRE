namespace DoomRE;

/// <summary>Application-scope IWAD, PWAD, warp, skill, and demo launch overrides.</summary>
[App]
public record AppLaunchConfig
{
    /// <summary>Gets an explicit IWAD filename or filesystem path.</summary>
    [ConfigOption("IWAD filename or path (for example DOOM.WAD, DOOM2.WAD, or a full .wad path).")]
    public string? Iwad { get; init; }

    /// <summary>Gets optional PWAD mod paths layered on top of the active IWAD.</summary>
    [ConfigOption("One or more PWAD mod files to load on top of the IWAD.")]
    public string[] File { get; init; } = [];

    /// <summary>Gets an optional direct map warp target (for example E1M1, MAP01, 1,1, or 1).</summary>
    [ConfigOption("Warp directly to a map (E1M1, MAP01, '1 1', '1,1', or map number).")]
    public string? Warp { get; init; }

    /// <summary>Gets the starting difficulty level (1..5; 3 = Hurt Me Plenty).</summary>
    [ConfigOption("Starting skill level (1 = Baby .. 5 = Nightmare!).", ValidValuesHint = "1..5")]
    public int Skill { get; init; } = 3;

    /// <summary>Gets an optional demo lump name or .lmp file path to play at 35 Hz.</summary>
    [ConfigOption("Play an IWAD demo lump (for example DEMO1) or external .lmp file at 35 Hz.")]
    public string? PlayDemo { get; init; }

    /// <summary>Gets an optional demo lump name or .lmp file path to run uncapped and exit on completion.</summary>
    [ConfigOption("Run a demo lump or .lmp file uncapped and exit on completion.")]
    public string? TimeDemo { get; init; }

    /// <summary>Gets an optional demo output filename for recording gameplay to a .lmp file.</summary>
    [ConfigOption("Record gameplay to a .lmp demo file (press Q to stop and save).")]
    public string? Record { get; init; }

    /// <summary>Gets the number of 35 Hz tics stepped per rendered frame during timedemo playback (1..64).</summary>
    [ConfigOption("Tics stepped per rendered frame during --time-demo playback (1..64).", ValidValuesHint = "1..64")]
    public int DemoSpeed { get; init; } = 1;
}

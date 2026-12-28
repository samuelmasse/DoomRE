namespace DoomRE;

/// <summary>Normalized startup, gameplay rule, demo, and multiplayer options derived from <see cref="AlvorKit"/> config records.</summary>
[App]
public class AppLaunchOptions(AppLaunchConfig launch, AppRulesConfig rules, AppNetConfig net)
{
    private static readonly AppLaunchOptions DefaultInstance = new(new(), new(), new());

    private readonly (int? Episode, int? Map) warp = ParseWarp(launch.Warp);

    /// <summary>Gets a default options instance with no startup overrides.</summary>
    public static AppLaunchOptions Default => DefaultInstance;

    /// <summary>Gets the explicitly requested IWAD path or filename, if any.</summary>
    public string? IwadPath => string.IsNullOrWhiteSpace(launch.Iwad) ? null : launch.Iwad;

    /// <summary>Gets explicitly requested PWAD paths passed via <c>--file</c>.</summary>
    public IReadOnlyList<string> PwadPaths => launch.File ?? [];

    /// <summary>Gets the optional warp episode (1..4 for DOOM 1, 1 for DOOM II).</summary>
    public int? WarpEpisode => warp.Episode;

    /// <summary>Gets the optional warp map number (1..9 or 1..32).</summary>
    public int? WarpMap => warp.Map;

    /// <summary>Gets the starting skill (0..4; default 2 = Hurt Me Plenty).</summary>
    public int Skill => Math.Clamp(launch.Skill - 1, 0, 4);

    /// <summary>Gets the optional demo lump or file name passed via <c>--play-demo</c> or <c>--time-demo</c>.</summary>
    public string? PlayDemo => !string.IsNullOrWhiteSpace(launch.TimeDemo) ? launch.TimeDemo : launch.PlayDemo;

    /// <summary>Gets whether uncapped <c>--time-demo</c> playback (exit on demo end) was requested.</summary>
    public bool TimeDemo => !string.IsNullOrWhiteSpace(launch.TimeDemo);

    /// <summary>Gets the number of 35 Hz demo tics stepped per rendered frame in <c>--time-demo</c> mode (1..64).</summary>
    public int DemoSpeed => Math.Clamp(launch.DemoSpeed, 1, 64);

    /// <summary>Gets the optional demo output name passed via <c>--record</c>.</summary>
    public string? RecordDemo => string.IsNullOrWhiteSpace(launch.Record) ? null : launch.Record;

    /// <summary>Gets whether a direct warp was requested on startup.</summary>
    public bool HasWarp => warp.Map.HasValue;

    /// <summary>Gets whether <c>--no-monsters</c> was specified.</summary>
    public bool NoMonsters => rules.NoMonsters;

    /// <summary>Gets whether <c>--fast</c> was specified.</summary>
    public bool FastMonsters => rules.Fast;

    /// <summary>Gets whether <c>--respawn</c> was specified.</summary>
    public bool RespawnMonsters => rules.Respawn;

    /// <summary>Gets whether <c>--endoom</c> was explicitly requested to print the DOS exit screen.</summary>
    public bool ShowEndoom => rules.Endoom;

    /// <summary>Gets the deathmatch mode (0 = SP/Coop, 1 = DM1, 2 = DM2).</summary>
    public int Deathmatch => rules.AltDeath ? 2 : rules.Deathmatch ? 1 : 0;

    /// <summary>Gets requested multiplayer host player count (2..4), or 0 for local play.</summary>
    public int HostPlayerCount => net.Host >= 2 ? Math.Clamp(net.Host, 2, 4) : 0;

    /// <summary>Gets requested remote host address passed via <c>--join</c>, if any.</summary>
    public string? JoinAddress => string.IsNullOrWhiteSpace(net.Join) ? null : net.Join;

    /// <summary>Gets UDP port override passed via <c>--port</c> (default 5029).</summary>
    public int Port => Math.Clamp(net.Port, 1024, 65535);

    /// <summary>Gets whether <c>--extra-tic</c> redundant tic packets were requested.</summary>
    public bool ExtraTic => net.ExtraTic;

    /// <summary>Creates options targeting a specific <paramref name="iwadPath"/> with default gameplay rules.</summary>
    public static AppLaunchOptions ForIwad(string iwadPath) =>
        new(new() { Iwad = iwadPath }, new(), new());

    private static (int? Episode, int? Map) ParseWarp(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return (null, null);

        var text = raw.Trim().ToUpperInvariant();

        if (text.StartsWith("MAP", StringComparison.Ordinal)
            && int.TryParse(text[3..], CultureInfo.InvariantCulture, out var mapNum))
            return (1, mapNum);

        if (text.Length >= 4 && text[0] == 'E' && text[2] == 'M'
            && int.TryParse(text.AsSpan(1, 1), CultureInfo.InvariantCulture, out var ep)
            && int.TryParse(text.AsSpan(3), CultureInfo.InvariantCulture, out var mp))
            return (ep, mp);

        var parts = text.Split([' ', ',', ':', '/'], StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length >= 2
            && int.TryParse(parts[0], CultureInfo.InvariantCulture, out var first)
            && int.TryParse(parts[1], CultureInfo.InvariantCulture, out var second))
            return (first, second);

        if (parts.Length == 1 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out var single))
            return (1, single);

        return (null, null);
    }
}

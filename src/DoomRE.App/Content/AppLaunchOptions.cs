namespace DoomRE;

/// <summary>Parsed command-line launch options matching classic DOOM and netplay flags.</summary>
[App]
public class AppLaunchOptions
{
    private readonly LaunchGameData game;
    private readonly LaunchRuleData rules;
    private readonly LaunchNetData net;

    /// <summary>Gets the explicitly requested IWAD path or filename, if any.</summary>
    public string? IwadPath => game.IwadPath;
    /// <summary>Gets explicitly requested PWAD paths passed via <c>-file</c>.</summary>
    public IReadOnlyList<string> PwadPaths => game.PwadPaths;
    /// <summary>Gets the optional warp episode (1..4 for DOOM 1, 1 for DOOM II).</summary>
    public int? WarpEpisode => game.WarpEpisode;
    /// <summary>Gets the optional warp map number (1..9 or 1..32).</summary>
    public int? WarpMap => game.WarpMap;
    /// <summary>Gets the starting skill (0..4; default 2 = Hurt Me Plenty).</summary>
    public int Skill => game.Skill;
    /// <summary>Gets the optional demo lump or file name passed via <c>-playdemo</c> or <c>-timedemo</c>.</summary>
    public string? PlayDemo => game.PlayDemo;
    /// <summary>Gets whether uncapped <c>-timedemo</c> playback (exit on demo end) was requested.</summary>
    public bool TimeDemo => game.TimeDemo;
    /// <summary>Gets the number of 35 Hz demo tics stepped per rendered frame in <c>-timedemo</c> mode (1..64).</summary>
    public int DemoSpeed => rules.DemoSpeed;
    /// <summary>Gets the optional demo output name passed via <c>-record</c>.</summary>
    public string? RecordDemo => game.RecordDemo;
    /// <summary>Gets whether a direct warp was requested on startup.</summary>
    public bool HasWarp => game.WarpMap.HasValue;
    /// <summary>Gets whether <c>-nomonsters</c> was specified.</summary>
    public bool NoMonsters => rules.NoMonsters;
    /// <summary>Gets whether <c>-fast</c> was specified.</summary>
    public bool FastMonsters => rules.FastMonsters;
    /// <summary>Gets whether <c>-respawn</c> was specified.</summary>
    public bool RespawnMonsters => rules.RespawnMonsters;
    /// <summary>Gets whether <c>-endoom</c> was explicitly requested to print the DOS exit screen.</summary>
    public bool ShowEndoom => rules.ShowEndoom;
    /// <summary>Gets the deathmatch mode (0 = SP/Coop, 1 = DM1, 2 = DM2).</summary>
    public int Deathmatch => rules.Deathmatch;
    /// <summary>Gets requested multiplayer host player count (2..4), or 0 for local play.</summary>
    public int HostPlayerCount => net.HostPlayerCount;
    /// <summary>Gets requested remote host address passed via <c>-join</c>, if any.</summary>
    public string? JoinAddress => net.JoinAddress;
    /// <summary>Gets UDP port override passed via <c>-port</c> (default 5029).</summary>
    public int Port => net.Port;
    /// <summary>Gets whether <c>-extratic</c> redundant tic packets were requested.</summary>
    public bool ExtraTic => net.ExtraTic;

    /// <summary>Parses options from the current process command-line arguments.</summary>
    public AppLaunchOptions()
    {
        (game, rules, net) = ParseCore(Environment.GetCommandLineArgs().AsSpan(1));
    }

    private AppLaunchOptions(LaunchGameData game, LaunchRuleData rules, LaunchNetData net)
    {
        this.game = game;
        this.rules = rules;
        this.net = net;
    }

    /// <summary>Parses options from <paramref name="args"/>.</summary>
    public static AppLaunchOptions Parse(ReadOnlySpan<string> args)
    {
        var (g, r, n) = ParseCore(args);
        return new(g, r, n);
    }

    private static (LaunchGameData, LaunchRuleData, LaunchNetData) ParseCore(ReadOnlySpan<string> args)
    {
        var pwads = new List<string>();
        var game = new LaunchGameData { Skill = 2, PwadPaths = pwads };
        var rules = new LaunchRuleData { DemoSpeed = 1 };
        var net = new LaunchNetData { Port = 5029 };

        for (var i = 0; i < args.Length; i++)
            ApplyFlag(args, ref i, ref game, ref rules, ref net);

        return (game, rules, net);
    }

    private static void ApplyFlag(
        ReadOnlySpan<string> args,
        ref int i,
        ref LaunchGameData game,
        ref LaunchRuleData rules,
        ref LaunchNetData net)
    {
        var arg = NormalizeFlag(args[i]);

        if (arg.Equals("-iwad", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            game.IwadPath = args[++i];
        else if (arg.Equals("-file", StringComparison.OrdinalIgnoreCase))
            CollectPwads(args, ref i, game.PwadPaths);
        else if (arg.Equals("-warp", StringComparison.OrdinalIgnoreCase))
            ParseWarp(args, ref i, ref game);
        else if (arg.Equals("-skill", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out var skill))
            game.Skill = Math.Clamp(skill - 1, 0, 4);
        else if (arg.Equals("-playdemo", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            game.PlayDemo = args[++i];
        else if (arg.Equals("-timedemo", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
        {
            game.PlayDemo = args[++i];
            game.TimeDemo = true;
        }
        else if (arg.Equals("-demospeed", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length
            && int.TryParse(args[++i], out var speed))
            rules.DemoSpeed = Math.Clamp(speed, 1, 64);
        else if (arg.Equals("-record", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            game.RecordDemo = args[++i];
        else ApplyRuleOrNetFlag(arg, args, ref i, ref rules, ref net);
    }

    private static void ApplyRuleOrNetFlag(
        string arg,
        ReadOnlySpan<string> args,
        ref int i,
        ref LaunchRuleData rules,
        ref LaunchNetData net)
    {
        if (arg.Equals("-nomonsters", StringComparison.OrdinalIgnoreCase))
            rules.NoMonsters = true;
        else if (arg.Equals("-fast", StringComparison.OrdinalIgnoreCase))
            rules.FastMonsters = true;
        else if (arg.Equals("-respawn", StringComparison.OrdinalIgnoreCase))
            rules.RespawnMonsters = true;
        else if (arg.Equals("-deathmatch", StringComparison.OrdinalIgnoreCase))
            rules.Deathmatch = 1;
        else if (arg.Equals("-altdeath", StringComparison.OrdinalIgnoreCase))
            rules.Deathmatch = 2;
        else if (arg.Equals("-host", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out var hostN))
            net.HostPlayerCount = Math.Clamp(hostN, 2, 4);
        else if (arg.Equals("-join", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            net.JoinAddress = args[++i];
        else if (arg.Equals("-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[++i], out var port))
            net.Port = Math.Clamp(port, 1024, 65535);
        else if (arg.Equals("-extratic", StringComparison.OrdinalIgnoreCase))
            net.ExtraTic = true;
        else if (arg.Equals("-endoom", StringComparison.OrdinalIgnoreCase))
            rules.ShowEndoom = true;
    }

    private static void CollectPwads(ReadOnlySpan<string> args, ref int i, List<string> pwads)
    {
        while (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
            pwads.Add(args[++i]);
    }

    private static string NormalizeFlag(string raw) =>
        raw.StartsWith("--", StringComparison.Ordinal) ? raw[1..] : raw;

    private static void ParseWarp(ReadOnlySpan<string> args, ref int index, ref LaunchGameData game)
    {
        if (index + 1 >= args.Length || !int.TryParse(args[index + 1], out var first))
            return;

        index++;

        if (index + 1 < args.Length && !args[index + 1].StartsWith('-') && int.TryParse(args[index + 1], out var second))
        {
            index++;
            game.WarpEpisode = first;
            game.WarpMap = second;
            return;
        }

        game.WarpEpisode = 1;
        game.WarpMap = first;
    }

    private struct LaunchGameData
    {
        public string? IwadPath;
        public List<string> PwadPaths;
        public int? WarpEpisode;
        public int? WarpMap;
        public int Skill;
        public string? PlayDemo;
        public string? RecordDemo;
        public bool TimeDemo;
    }

    private struct LaunchRuleData
    {
        public bool NoMonsters;
        public bool FastMonsters;
        public bool RespawnMonsters;
        public int Deathmatch;
        public int DemoSpeed;
        public bool ShowEndoom;
    }

    private struct LaunchNetData
    {
        public int HostPlayerCount;
        public string? JoinAddress;
        public int Port;
        public bool ExtraTic;
    }
}

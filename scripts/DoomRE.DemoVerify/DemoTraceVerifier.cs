namespace DoomRE;

/// <summary>Replays single-level and multi-level DOOM <c>.lmp</c> demos headlessly across intermissions and finales.</summary>
public class DemoTraceVerifier
{
    /// <summary>Runs <paramref name="demo"/> to completion inside an existing headless app scope and returns its final summary.</summary>
    public DemoCampaignResult Run(
        InjectorScopeGraph scopes,
        AppScope app,
        AppWadContent wad,
        AppGameCatalog catalog,
        WadDemo demo)
    {
        var world = scopes.Scope<WorldScope>(app, "demo-world");

        try
        {
            ConfigureSession(world, demo);
            scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldLoader>().Run());
            world.Get<WorldDemoRunner>().StartPlayback(demo);
            return StepCampaign(scopes, world, wad, catalog);
        }
        finally
        {
            scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldUnloader>().Run());
            scopes.End(world);
        }
    }

    /// <summary>Creates an isolated headless <see cref="AppScope"/> for <paramref name="iwadPath"/>.</summary>
    public static (InjectorScopeGraph Scopes, AppScope App, AppWadContent Wad) CreateHeadlessApp(
        string iwadPath,
        RootGameDataConfig gameData)
    {
        var logRuntime = new LogRuntime(TextWriter.Null);
        var injector = new Injector();
        injector.Add(logRuntime.Log);
        var scopes = new InjectorScopeGraph(injector, "headless-root");
        var root = scopes.Scope<RootScope>(injector, "root");
        root.Add(new GameUserPaths("DoomRE"));
        string[] launchArgs = string.IsNullOrWhiteSpace(gameData.GameData)
            ? ["--iwad", iwadPath]
            : ["--game-data", gameData.GameData, "--iwad", iwadPath];
        var config = new ConfigBuilder()
            .WithEnvPrefix("DOOMRE")
            .WithEnvironment(new Dictionary<string, string?>())
            .Add<RootGameDataConfig>()
            .Add<AppLaunchConfig>()
            .Add<AppRulesConfig>()
            .Add<AppNetConfig>()
            .Build(launchArgs);
        root.Handler(new RootConfigHandler(config));
        root.Add(config);
        var app = scopes.Scope<AppScope>(root, "headless-app");
        scopes.Run<AppLoaderScope>(app, static l => l.Get<AppLoader>().Run());
        var wad = app.Get<AppWadContent>();

        if (!wad.IsLoaded)
            throw new FileNotFoundException(wad.MissingReason);

        return (scopes, app, wad);
    }

    /// <summary>Loads a demo either from a filesystem <c>.lmp</c> path or a WAD lump name.</summary>
    public static WadDemo LoadDemo(AppWadContent wad, string demoSpec)
    {
        if (File.Exists(demoSpec))
            return WadDemo.Parse(File.ReadAllBytes(demoSpec));

        var idx = wad.Archive.FindLump(demoSpec);
        return WadDemo.Parse(wad.Archive.GetBytes(idx));
    }

    private static void ConfigureSession(WorldScope world, WadDemo demo)
    {
        var session = world.Get<WorldSession>();
        session.StartNewGame((DoomSkill)demo.Skill, demo.Episode, demo.Map, AppLaunchOptions.Default);
        session.State.Rules.Deathmatch = demo.Deathmatch;
        session.State.Rules.RespawnMonsters = demo.Respawn;
        session.State.Rules.FastMonsters = demo.Fast;
        session.State.Rules.NoMonsters = demo.NoMonsters;
        session.State.Totals.ConsolePlayer = demo.ConsolePlayer;
        session.State.Totals.DisplayPlayer = demo.ConsolePlayer;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
            session.PlayersInGame[i] = demo.PlayersInGame[i];

        world.Get<WorldRandom>().Clear();
    }

    private static DemoCampaignResult StepCampaign(
        InjectorScopeGraph scopes,
        WorldScope world,
        AppWadContent wad,
        AppGameCatalog catalog)
    {
        var session = world.Get<WorldSession>();
        var demoRunner = world.Get<WorldDemoRunner>();
        var intermission = world.Get<WorldIntermissionRunner>();
        var finale = world.Get<WorldFinaleRunner>();
        var random = world.Get<WorldRandom>();
        var cmds = new DoomTicCmd[WorldSession.MaxPlayers];
        var visited = new List<string>();
        var tic = 0;
        var mapsCleared = 0;
        var finalesEntered = 0;
        LevelScope? level = null;
        DemoTicTrace lastSnapshot = default;

        try
        {
            level = LoadLevel(scopes, world, wad, catalog, session, visited);

            while (demoRunner.TryReadNextTic(cmds))
            {
                var prevState = session.State.GameState;
                lastSnapshot = StepOneTic(tic, cmds, session, intermission, finale, random, level, lastSnapshot);

                if (prevState != DoomGameState.Finale && session.State.GameState == DoomGameState.Finale)
                    finalesEntered++;

                tic++;
                ProcessPendingAction(scopes, world, wad, catalog, session, intermission, visited,
                    ref level, ref mapsCleared, ref finalesEntered);
            }

            return new(tic, mapsCleared, finalesEntered, visited, lastSnapshot);
        }
        finally
        {
            UnloadLevel(scopes, ref level);
        }
    }

    private static DemoTicTrace StepOneTic(
        int tic,
        DoomTicCmd[] cmds,
        WorldSession session,
        WorldIntermissionRunner intermission,
        WorldFinaleRunner finale,
        WorldRandom random,
        LevelScope? level,
        DemoTicTrace previous)
    {
        if (session.State.GameState == DoomGameState.Level && level != null)
        {
            var sim = level.Get<LevelSimulation>();
            sim.Tick(cmds);
            return Capture(tic, (int)session.State.GameState, session, sim.LevelTime, random, level.Get<LevelThinkerOrder>());
        }

        if (session.State.GameState == DoomGameState.Intermission)
            intermission.Tick(cmds);
        else if (session.State.GameState == DoomGameState.Finale)
            finale.Tick(cmds);

        return previous with
        {
            Tic = tic,
            GameState = (int)session.State.GameState,
            RngIndex = random.SimulationIndex,
        };
    }

    private static void ProcessPendingAction(
        InjectorScopeGraph scopes,
        WorldScope world,
        AppWadContent wad,
        AppGameCatalog catalog,
        WorldSession session,
        WorldIntermissionRunner intermission,
        List<string> visited,
        ref LevelScope? level,
        ref int mapsCleared,
        ref int finalesEntered)
    {
        var act = session.State.PendingAction;

        if (act == DoomGameAction.None)
            return;

        session.State.PendingAction = DoomGameAction.None;

        if (act == DoomGameAction.Completed)
        {
            var lt = level != null ? level.Get<LevelSimulation>().LevelTime : 0;
            mapsCleared++;
            intermission.BeginCompleted(lt);

            if (session.State.GameState == DoomGameState.Finale)
                finalesEntered++;

            UnloadLevel(scopes, ref level);
        }
        else if (act == DoomGameAction.WorldDone)
        {
            session.State.Map = session.Intermission.Summary.NextMapIndex + 1;
            UnloadLevel(scopes, ref level);
            level = LoadLevel(scopes, world, wad, catalog, session, visited);
        }
        else if (act == DoomGameAction.LoadLevel)
        {
            UnloadLevel(scopes, ref level);
            level = LoadLevel(scopes, world, wad, catalog, session, visited);
        }
    }

    private static LevelScope LoadLevel(
        InjectorScopeGraph scopes,
        WorldScope world,
        AppWadContent wad,
        AppGameCatalog catalog,
        WorldSession session,
        List<string> visited)
    {
        session.State.GameState = DoomGameState.Level;
        var ep = session.State.Episode;
        var mp = session.State.Map;
        var lump = catalog.GetMapLumpName(wad.Identity.Mode, ep, mp);
        visited.Add(lump);
        var level = scopes.Scope<LevelScope>(world, lump).With(new LevelDescriptor(ep, mp, lump));
        scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelLoader>().Run());
        return level;
    }

    private static void UnloadLevel(InjectorScopeGraph scopes, ref LevelScope? level)
    {
        if (level == null)
            return;

        scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelUnloader>().Run());
        scopes.End(level);
        level = null;
    }

    private static DemoTicTrace Capture(
        int tic,
        int gs,
        WorldSession session,
        int levelTime,
        WorldRandom random,
        LevelThinkerOrder thinkers)
    {
        var p = session.Players[session.State.Totals.ConsolePlayer];
        var hasMo = thinkers.TryGet(p.Data.MobjSlot, out var mo);
        var pos = hasMo ? mo.Position : Vec3i.Zero;
        var mom = hasMo ? mo.Momentum : Vec3i.Zero;
        var ang = hasMo ? mo.Angle : 0u;
        return new(tic, gs, session.State.Episode, session.State.Map, levelTime, pos.X, pos.Y, pos.Z, ang,
            mom.X, mom.Y, p.Data.Combat.Health, p.Data.Meta.KillCount, random.SimulationIndex);
    }
}

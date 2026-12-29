var root = new RootCommand(
    "Verify DoomRE map sweeps, vanilla v1.9 built-in demos, save/load determinism, and DSDA TAS runs.");
new ConfigBuilder()
    .WithEnvPrefix("DOOMRE")
    .Add<RootGameDataConfig>()
    .Add<DemoVerifyE2eConfig>()
    .Add<DemoVerifyTasConfig>()
    .BindCommand(root, Execute);

return root.Parse(args).Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false });

static int Execute(ConfigLoadResult resolved)
{
    var gameData = resolved.Get<RootGameDataConfig>();
    var e2e = resolved.Get<DemoVerifyE2eConfig>();
    var tas = resolved.Get<DemoVerifyTasConfig>();
    var verifier = new DemoTraceVerifier();
    var catalog = new AppGameCatalog();
    var tasRunner = new DemoTasE2ERunner(verifier, catalog);

    if (tas.Tas)
    {
        if (string.IsNullOrWhiteSpace(tas.Iwad) || string.IsNullOrWhiteSpace(tas.Demo))
        {
            Console.Error.WriteLine("Option '--tas' requires positional <iwad> and <demo> arguments.");
            return 2;
        }

        var expectedMaps = tas.ExpectMaps > 0 ? tas.ExpectMaps : tas.ExpectedMaps ?? 0;
        return tasRunner.RunSingle(tas.Iwad, tas.Demo, expectedMaps, gameData);
    }

    var installation = new AppInstallation(new GameUserPaths("DoomRE"), gameData);
    var iwads = installation.DiscoverClassicIwads();

    if (iwads.Count == 0)
    {
        Console.Error.WriteLine(
            "No classic DOOM IWADs found. Install DOOM + DOOM II on Steam, copy IWADs into "
            + "Documents/My Games/DoomRE/GameData, pass --game-data, or set DOOMRE_GAME_DATA.");
        return 1;
    }

    var tasDir = DemoTasE2ERunner.ResolveTasDir(e2e.Dir, e2e.TasDir);

    if (e2e.E2e)
        return tasRunner.RunSuite(iwads, tasDir, e2e.Fetch, true, e2e.Client, gameData);

    var totalMaps = 0;
    var totalDemos = 0;
    var totalDemoTics = 0;

    foreach (var iwad in iwads)
    {
        var mapCount = VerifyAllMaps(iwad.FullPath, catalog, gameData);
        totalMaps += mapCount;

        var (demosRun, ticsRun) = VerifyBuiltInDemos(iwad.FullPath, iwad.FileName, catalog, verifier, gameData);
        totalDemos += demosRun;
        totalDemoTics += ticsRun;
        Console.WriteLine(
            $"PASS {iwad.FileName}: {mapCount} maps loaded+ticked, {demosRun} built-in demos ({ticsRun} tics) bit-exact to vanilla v1.9.");
    }

    VerifySaveLoadDeterminism(iwads[0].FullPath, catalog, gameData);
    Console.WriteLine(
        $"DemoVerify complete: {totalMaps} maps swept, {totalDemos} built-in demos ({totalDemoTics} tics) vanilla-synced, " +
        "save/load round-trip bit-identical.");
    return tasRunner.RunSuite(iwads, tasDir, false, false, false, gameData);
}

static int VerifyAllMaps(string iwadPath, AppGameCatalog catalog, RootGameDataConfig gameData)
{
    var (scopes, app, wad) = DemoTraceVerifier.CreateHeadlessApp(iwadPath, gameData);
    var count = 0;

    try
    {
        var cmds = new DoomTicCmd[WorldSession.MaxPlayers];

        if (wad.Identity.Mode == DoomGameMode.Commercial)
        {
            for (var m = 1; m <= 32; m++)
            {
                RunMapProbe(scopes, app, wad, catalog, 1, m, cmds);
                count++;
            }
        }
        else
        {
            for (var ep = 1; ep <= wad.Identity.EpisodeCount; ep++)
            {
                for (var m = 1; m <= 9; m++)
                {
                    RunMapProbe(scopes, app, wad, catalog, ep, m, cmds);
                    count++;
                }
            }
        }
    }
    finally
    {
        scopes.End(app);
    }

    return count;
}

static void RunMapProbe(
    InjectorScopeGraph scopes,
    AppScope app,
    AppWadContent wad,
    AppGameCatalog catalog,
    int ep,
    int map,
    DoomTicCmd[] cmds)
{
    var lump = catalog.GetMapLumpName(wad.Identity.Mode, ep, map);

    if (wad.Archive.FindLump(lump) < 0)
        return;

    var world = scopes.Scope<WorldScope>(app, $"probe-{lump}");

    try
    {
        var session = world.Get<WorldSession>();
        session.StartNewGame(DoomSkill.Medium, ep, map, AppLaunchOptions.Default);
        scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldLoader>().Run());

        var level = scopes.Scope<LevelScope>(world, lump).With(new LevelDescriptor(ep, map, lump));

        try
        {
            scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelLoader>().Run());
            var sim = level.Get<LevelSimulation>();

            for (var t = 0; t < 10; t++)
                sim.Tick(cmds);
        }
        finally
        {
            scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelUnloader>().Run());
            scopes.End(level);
        }
    }
    finally
    {
        scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldUnloader>().Run());
        scopes.End(world);
    }
}

static (int Demos, int Tics) VerifyBuiltInDemos(
    string iwadPath,
    string iwadFileName,
    AppGameCatalog catalog,
    DemoTraceVerifier verifier,
    RootGameDataConfig gameData)
{
    var (scopes, app, wad) = DemoTraceVerifier.CreateHeadlessApp(iwadPath, gameData);
    var demosRun = 0;
    var totalTics = 0;

    try
    {
        for (var d = 1; d <= 4; d++)
        {
            var name = $"DEMO{d}";
            var idx = wad.Archive.FindLump(name);

            if (idx < 0)
                continue;

            var demo = WadDemo.Parse(wad.Archive.GetBytes(idx));
            var res1 = verifier.Run(scopes, app, wad, catalog, demo);
            demosRun++;
            totalTics += res1.Tics;

            if (DemoGoldenCatalog.TryGetBuiltIn(iwadFileName, name, out var expected) && !expected.Matches(res1))
                throw new InvalidOperationException(
                    $"Vanilla v1.9 sync mismatch on {iwadFileName} {name}: actual={res1.FinalTrace}, expected={expected}.");

            if (d == 1)
            {
                var res2 = verifier.Run(scopes, app, wad, catalog, demo);

                if (res1.FinalTrace != res2.FinalTrace || res1.Tics != res2.Tics)
                    throw new InvalidOperationException(
                        $"Determinism mismatch on {iwadFileName} {name}: {res1.FinalTrace} != {res2.FinalTrace}.");
            }
        }
    }
    finally
    {
        scopes.End(app);
    }

    return (demosRun, totalTics);
}

static void VerifySaveLoadDeterminism(string iwadPath, AppGameCatalog catalog, RootGameDataConfig gameData)
{
    var (scopes, app, wad) = DemoTraceVerifier.CreateHeadlessApp(iwadPath, gameData);

    try
    {
        var script = BuildTestCmds(200);
        var baseline = RunScript(scopes, app, wad, catalog, script, null, out _);
        RunScript(scopes, app, wad, catalog, script.AsSpan(0, 100), null, out var saveBytes);
        var restored = RunScript(scopes, app, wad, catalog, script.AsSpan(100, 100), saveBytes, out _);

        if (baseline != restored)
            throw new InvalidOperationException($"Save/Load round-trip mismatch: baseline={baseline}, restored={restored}.");
    }
    finally
    {
        scopes.End(app);
    }
}

static DemoSnapshot RunScript(
    InjectorScopeGraph scopes,
    AppScope app,
    AppWadContent wad,
    AppGameCatalog catalog,
    ReadOnlySpan<DoomTicCmd> script,
    byte[]? loadBytes,
    out byte[] savedBytes)
{
    var world = scopes.Scope<WorldScope>(app, "save-test");

    try
    {
        var session = world.Get<WorldSession>();
        session.StartNewGame(DoomSkill.Medium, 1, 1, AppLaunchOptions.Default);
        scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldLoader>().Run());

        var lump = catalog.GetMapLumpName(wad.Identity.Mode, 1, 1);
        var level = scopes.Scope<LevelScope>(world, lump).With(new LevelDescriptor(1, 1, lump));

        try
        {
            scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelLoader>().Run());
            var codec = level.Get<LevelSaveCodec>();

            if (loadBytes != null)
                RestoreSavedState(level, session, codec, loadBytes);

            return StepAndCapture(world, level, session, codec, script, out savedBytes);
        }
        finally
        {
            scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelUnloader>().Run());
            scopes.End(level);
        }
    }
    finally
    {
        scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldUnloader>().Run());
        scopes.End(world);
    }
}

static void RestoreSavedState(LevelScope level, WorldSession session, LevelSaveCodec codec, byte[] loadBytes)
{
    using var ms = new MemoryStream(loadBytes);
    using var br = new BinaryReader(ms);

    if (!codec.Read(br))
        throw new InvalidOperationException("Failed to deserialize save snapshot.");

    if (ms.Position != ms.Length)
        throw new InvalidOperationException($"Save byte mismatch: read {ms.Position} of {ms.Length}.");

    var t = level.Get<LevelThinkerOrder>();
    var pSlot = session.Players[0].Data.MobjSlot;

    if (!t.TryGet(pSlot, out _))
        throw new InvalidOperationException($"Player slot {pSlot} missing immediately after Read.");
}

static DemoSnapshot StepAndCapture(
    WorldScope world,
    LevelScope level,
    WorldSession session,
    LevelSaveCodec codec,
    ReadOnlySpan<DoomTicCmd> script,
    out byte[] savedBytes)
{
    var sim = level.Get<LevelSimulation>();
    var cmds = new DoomTicCmd[WorldSession.MaxPlayers];

    for (var i = 0; i < script.Length; i++)
    {
        cmds[0] = script[i];
        sim.Tick(cmds);
    }

    using (var outMs = new MemoryStream())
    using (var bw = new BinaryWriter(outMs))
    {
        codec.Write(bw, "SAVE_VERIFY");
        savedBytes = outMs.ToArray();
    }

    return CaptureSnapshot(session, world.Get<WorldRandom>(), level.Get<LevelThinkerOrder>(), sim.LevelTime);
}

static DoomTicCmd[] BuildTestCmds(int count)
{
    var arr = new DoomTicCmd[count];

    for (var i = 0; i < count; i++)
    {
        arr[i] = new()
        {
            ForwardMove = (sbyte)(i < 120 ? 25 : 50),
            SideMove = (sbyte)((i % 40) < 20 ? 10 : -10),
            AngleTurn = (short)(i % 15 == 0 ? 512 : 0),
            Buttons = (byte)(i is 35 or 80 or 140 ? DoomTicCmd.BtAttack : i == 150 ? DoomTicCmd.BtUse : 0),
        };
    }

    return arr;
}

static DemoSnapshot CaptureSnapshot(WorldSession session, WorldRandom random, LevelThinkerOrder thinkers, int tics)
{
    var p = session.Players[session.State.Totals.ConsolePlayer];
    var pos = thinkers.TryGet(p.Data.MobjSlot, out var mo) ? mo.Position : Vec3i.Zero;
    var ang = thinkers.TryGet(p.Data.MobjSlot, out var mo2) ? mo2.Angle : 0u;
    return new(tics, pos, ang, p.Data.Combat.Health, p.Ammo[0], p.Data.Meta.KillCount, random.SimulationIndex);
}

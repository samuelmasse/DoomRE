var config = new ConfigBuilder()
    .WithDescription("Verify DoomRE 2-player UDP loopback Co-op and Deathmatch 2.0 lockstep networking.")
    .WithEnvPrefix("DOOMRE")
    .Add<RootGameDataConfig>()
    .Build(args);

if (config.Handled)
{
    if (config.OutputText != null)
        Console.Write(config.OutputText);

    if (config.ErrorMessage != null)
        Console.Error.WriteLine(config.ErrorMessage);

    return config.ExitCode;
}

var installation = new AppInstallation(new GameUserPaths("DoomRE"), config.Get<RootGameDataConfig>());
var catalog = new AppGameCatalog();
var iwads = installation.DiscoverClassicIwads();

if (iwads.Count == 0)
{
    Console.Error.WriteLine(
        "No classic DOOM IWADs found. Install DOOM + DOOM II on Steam, copy IWADs into "
        + "Documents/My Games/DoomRE/GameData, pass --game-data, or set DOOMRE_GAME_DATA.");
    return 1;
}

var doom1 = iwads.First(static w => w.FileName.Equals("DOOM.WAD", StringComparison.OrdinalIgnoreCase));
var doom2Idx = iwads.FindIndex(static w => w.FileName.Equals("DOOM2.WAD", StringComparison.OrdinalIgnoreCase));
var doom2 = doom2Idx >= 0 ? iwads[doom2Idx] : doom1;

RunLoopbackLockstepTest(doom1.FullPath, catalog, 1, 1, 0, 15029, "Coop E1M1");
RunLoopbackLockstepTest(doom2.FullPath, catalog, 1, 1, 2, 15031, "Deathmatch 2.0 MAP01");
Console.WriteLine(
    "NetVerify complete: 2-player UDP loopback Coop & Deathmatch 2.0 lockstep verified bit-identically with 0 consistency failures.");
return 0;

static void RunLoopbackLockstepTest(
    string iwadPath,
    AppGameCatalog catalog,
    int episode,
    int map,
    int deathmatch,
    int port,
    string label)
{
    var hostNode = CreateNode(iwadPath);
    var clientNode = CreateNode(iwadPath);

    try
    {
        var startConfig = new NetStartPacket(2, (byte)DoomSkill.Medium, (byte)episode, (byte)map, (byte)deathmatch, 0);
        hostNode.Net.StartHost(port, 2, startConfig, true);
        clientNode.Net.StartClient($"127.0.0.1:{port}", port, true);
        WaitForLobbyStart(hostNode.Net, clientNode.Net, label);

        var hostPlay = StartWorldAndLevel(hostNode, catalog, hostNode.Net.StartInfo, hostNode.Net.LocalPlayerSlot);
        var clientPlay = StartWorldAndLevel(clientNode, catalog, clientNode.Net.StartInfo, clientNode.Net.LocalPlayerSlot);

        try
        {
            RunLockstepTics(hostNode, clientNode, hostPlay, clientPlay, label);

            if (hostNode.Net.ConsistencyFailures != 0 || clientNode.Net.ConsistencyFailures != 0)
                throw new InvalidOperationException(
                    $"{label}: Consistency failures detected (host={hostNode.Net.ConsistencyFailures}, " +
                    $"client={clientNode.Net.ConsistencyFailures}).");

            var hSnap = SnapshotPlayers(hostPlay);
            var cSnap = SnapshotPlayers(clientPlay);

            if (hSnap != cSnap)
                throw new InvalidOperationException($"{label}: Host/Client desync: host={hSnap}, client={cSnap}.");

            VerifyChatRoundTrip(hostNode.Net, clientNode.Net, label);
            VerifyInPlaceRespawn(hostNode, clientNode, hostPlay, clientPlay, 100, label);
            Console.WriteLine($"PASS {label} (UDP :{port}, lockstep + chat + in-place respawn, 0 consistency failures): {hSnap}");
        }
        finally
        {
            EndWorldAndLevel(hostNode, hostPlay);
            EndWorldAndLevel(clientNode, clientPlay);
        }
    }
    finally
    {
        hostNode.Net.Close();
        clientNode.Net.Close();
        hostNode.Scopes.End(hostNode.App);
        clientNode.Scopes.End(clientNode.App);
    }
}

static void WaitForLobbyStart(NetLockstepSession host, NetLockstepSession client, string label)
{
    var steps = 0;

    while ((!host.IsStarted || !client.IsStarted) && steps++ < 200)
    {
        host.Poll();
        client.Poll();
        Thread.Sleep(2);
    }

    if (!host.IsStarted || !client.IsStarted)
        throw new InvalidOperationException($"{label}: UDP lobby handshake failed to complete.");
}

static void RunLockstepTics(
    NetNode hostNode,
    NetNode clientNode,
    ActivePlay hostPlay,
    ActivePlay clientPlay,
    string label)
{
    var hostCmds = new DoomTicCmd[WorldSession.MaxPlayers];
    var clientCmds = new DoomTicCmd[WorldSession.MaxPlayers];

    for (var tic = 0; tic < 100; tic++)
    {
        var hCmd = new DoomTicCmd
        {
            ForwardMove = 35,
            SideMove = (sbyte)(tic % 20 < 10 ? 12 : -12),
            AngleTurn = (short)(tic % 12 == 0 ? 512 : 0),
            Consistancy = hostPlay.Sim.ComputeConsistancy(0),
            Buttons = (byte)(tic is 25 or 60 ? DoomTicCmd.BtAttack : 0),
        };
        var cCmd = new DoomTicCmd
        {
            ForwardMove = 25,
            SideMove = (sbyte)(tic % 16 < 8 ? -16 : 16),
            AngleTurn = (short)(tic % 10 == 0 ? -512 : 0),
            Consistancy = clientPlay.Sim.ComputeConsistancy(1),
            Buttons = (byte)(tic is 30 or 75 ? DoomTicCmd.BtAttack : 0),
        };
        StepSyncedTic(hostNode, clientNode, hostPlay, clientPlay, hostCmds, clientCmds, tic, hCmd, cCmd, label);
    }
}

static void StepSyncedTic(
    NetNode hostNode,
    NetNode clientNode,
    ActivePlay hostPlay,
    ActivePlay clientPlay,
    DoomTicCmd[] hostCmds,
    DoomTicCmd[] clientCmds,
    int tic,
    DoomTicCmd hCmd,
    DoomTicCmd cCmd,
    string label)
{
    hostNode.Net.SubmitLocalTic(tic, hCmd);
    clientNode.Net.SubmitLocalTic(tic, cCmd);

    var hostDone = false;
    var clientDone = false;

    for (var spin = 0; spin < 200 && (!hostDone || !clientDone); spin++)
    {
        hostNode.Net.Poll();
        clientNode.Net.Poll();

        if (!hostDone && hostNode.Net.TryConsumeTic(tic, hostCmds))
        {
            hostNode.Net.VerifyConsistency(tic, hostCmds, hostPlay.Sim.ComputeConsistancy);
            hostPlay.Sim.Tick(hostCmds);
            hostDone = true;
        }

        if (!clientDone && clientNode.Net.TryConsumeTic(tic, clientCmds))
        {
            clientNode.Net.VerifyConsistency(tic, clientCmds, clientPlay.Sim.ComputeConsistancy);
            clientPlay.Sim.Tick(clientCmds);
            clientDone = true;
        }

        if (!hostDone || !clientDone)
            Thread.Sleep(1);
    }

    if (!hostDone || !clientDone)
        throw new InvalidOperationException($"{label}: Lockstep stalled at tic {tic}.");
}

static NetNode CreateNode(string iwadPath)
{
    var logRuntime = new LogRuntime(TextWriter.Null);
    var injector = new Injector();
    injector.Add(logRuntime.Log);
    var scopes = new InjectorScopeGraph(injector, "net-root");
    var root = scopes.Scope<RootScope>(injector, "root");
    root.Add(new GameUserPaths("DoomRE"));
    var config = new ConfigBuilder()
        .WithEnvPrefix("DOOMRE")
        .WithEnvironment(new Dictionary<string, string?>())
        .Add<RootGameDataConfig>()
        .Add<AppLaunchConfig>()
        .Add<AppRulesConfig>()
        .Add<AppNetConfig>()
        .Build(["--iwad", iwadPath]);
    root.Handler(new RootConfigHandler(config));
    root.Add(config);
    var app = scopes.Scope<AppScope>(root, "net-app");
    scopes.Run<AppLoaderScope>(app, static l => l.Get<AppLoader>().Run());
    var wad = app.Get<AppWadContent>();

    if (!wad.IsLoaded)
        throw new FileNotFoundException(wad.MissingReason);

    return new(scopes, app, wad, app.Get<NetLockstepSession>());
}

static ActivePlay StartWorldAndLevel(NetNode node, AppGameCatalog catalog, NetStartPacket start, int localSlot)
{
    var world = node.Scopes.Scope<WorldScope>(node.App, "net-world");
    var session = world.Get<WorldSession>();
    session.StartNewGame((DoomSkill)start.Skill, start.Episode, start.Map, AppLaunchOptions.Default);
    session.State.Rules.IsNetGame = true;
    session.State.Rules.Deathmatch = start.Deathmatch;
    session.State.Totals.ConsolePlayer = localSlot;
    session.State.Totals.DisplayPlayer = localSlot;

    for (var i = 0; i < WorldSession.MaxPlayers; i++)
        session.PlayersInGame[i] = i < start.PlayerCount;

    node.Scopes.Run<WorldLoaderScope>(world, static l => l.Get<WorldLoader>().Run());
    var lump = catalog.GetMapLumpName(node.Wad.Identity.Mode, start.Episode, start.Map);
    var level = node.Scopes.Scope<LevelScope>(world, lump).With(new LevelDescriptor(start.Episode, start.Map, lump));
    node.Scopes.Run<LevelLoaderScope>(level, static l => l.Get<LevelLoader>().Run());
    return new(
        world,
        level,
        session,
        world.Get<WorldRandom>(),
        level.Get<LevelSimulation>(),
        level.Get<LevelThinkerOrder>());
}

static void EndWorldAndLevel(NetNode node, ActivePlay play)
{
    node.Scopes.Run<LevelLoaderScope>(play.Level, static l => l.Get<LevelUnloader>().Run());
    node.Scopes.End(play.Level);
    node.Scopes.Run<WorldLoaderScope>(play.World, static l => l.Get<WorldUnloader>().Run());
    node.Scopes.End(play.World);
}

static NetWorldSnap SnapshotPlayers(ActivePlay play)
{
    var p0 = play.Thinkers.TryGet(play.Session.Players[0].Data.MobjSlot, out var m0) ? m0.Position : Vec3i.Zero;
    var p1 = play.Thinkers.TryGet(play.Session.Players[1].Data.MobjSlot, out var m1) ? m1.Position : Vec3i.Zero;
    return new(p0, p1, play.Session.Players[0].Ammo[0], play.Session.Players[1].Ammo[0], play.Random.SimulationIndex);
}

static void VerifyChatRoundTrip(NetLockstepSession host, NetLockstepSession client, string label)
{
    host.SendChat("HELLO CLIENT");
    client.SendChat("ROGER HOST");

    var gotOnClient = false;
    var gotOnHost = false;

    for (var i = 0; i < 100 && (!gotOnClient || !gotOnHost); i++)
    {
        host.Poll();
        client.Poll();

        while (client.TryDequeueChat(out var msg))
        {
            if (msg.SenderSlot == 0 && msg.Text == "HELLO CLIENT")
                gotOnClient = true;
        }

        while (host.TryDequeueChat(out var msg))
        {
            if (msg.SenderSlot == 1 && msg.Text == "ROGER HOST")
                gotOnHost = true;
        }

        if (!gotOnClient || !gotOnHost)
            Thread.Sleep(2);
    }

    if (!gotOnClient || !gotOnHost)
        throw new InvalidOperationException($"{label}: Net chat round-trip failed (client={gotOnClient}, host={gotOnHost}).");
}

static void VerifyInPlaceRespawn(
    NetNode hostNode,
    NetNode clientNode,
    ActivePlay hostPlay,
    ActivePlay clientPlay,
    int startTic,
    string label)
{
    var oldSlotH = hostPlay.Session.Players[1].Data.MobjSlot;
    var oldSlotC = clientPlay.Session.Players[1].Data.MobjSlot;
    hostPlay.Level.Get<LevelDamage>().DamageMobj(hostPlay.Thinkers.Get(oldSlotH), -1, -1, 1000);
    clientPlay.Level.Get<LevelDamage>().DamageMobj(clientPlay.Thinkers.Get(oldSlotC), -1, -1, 1000);

    var hostCmds = new DoomTicCmd[WorldSession.MaxPlayers];
    var clientCmds = new DoomTicCmd[WorldSession.MaxPlayers];

    for (var tic = startTic; tic < startTic + 10; tic++)
    {
        var hCmd = new DoomTicCmd { Consistancy = hostPlay.Sim.ComputeConsistancy(0) };
        var cCmd = new DoomTicCmd
        {
            Consistancy = clientPlay.Sim.ComputeConsistancy(1),
            Buttons = (byte)(tic == startTic + 2 ? DoomTicCmd.BtUse : 0),
        };
        StepSyncedTic(hostNode, clientNode, hostPlay, clientPlay, hostCmds, clientCmds, tic, hCmd, cCmd, label);
    }

    if (hostPlay.Session.State.PendingAction != DoomGameAction.None
        || clientPlay.Session.State.PendingAction != DoomGameAction.None)
        throw new InvalidOperationException($"{label}: Net player death triggered full level reload instead of in-place respawn.");

    var hpH = hostPlay.Session.Players[1].Data.Combat.Health;
    var hpC = clientPlay.Session.Players[1].Data.Combat.Health;
    var newSlotH = hostPlay.Session.Players[1].Data.MobjSlot;
    var newSlotC = clientPlay.Session.Players[1].Data.MobjSlot;

    if (hpH != 100 || hpC != 100 || newSlotH == oldSlotH || newSlotC == oldSlotC)
        throw new InvalidOperationException($"{label}: Net player respawn failed (hpH={hpH}, hpC={hpC}, old={oldSlotH}, new={newSlotH}).");

    if (SnapshotPlayers(hostPlay) != SnapshotPlayers(clientPlay))
        throw new InvalidOperationException($"{label}: Host/Client desynced after net respawn.");
}

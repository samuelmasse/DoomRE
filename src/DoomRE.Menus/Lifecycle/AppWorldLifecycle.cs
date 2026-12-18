namespace DoomRE;

/// <summary>Owns creation and teardown of <see cref="WorldScope"/>, <see cref="LevelScope"/>, and screen transitions.</summary>
[App]
public class AppWorldLifecycle(
    Log log,
    RootScreen screen,
    RootState rootState,
    InjectorScopeGraph scopes,
    AppScope app,
    AppWadContent wadContent,
    AppGameCatalog catalog,
    AppLaunchOptions options,
    AppUserSettings settings,
    AppWorldPersistence persistence,
    AppPatchCache patches,
    AppFrameBuffer frameBuffer,
    AppScreenWipe screenWipe,
    AppVulkanPresenter presenter,
    AppVulkanAssets vulkanAssets,
    AppRemasterAssets remasterAssets,
    AppAudio audio)
{
    private WorldScope? activeWorld;
    private LevelScope? activeLevel;
    private int attractSequence;
    private bool pickerCanReturn;
    private Action<DemoCompletionSummary>? onDemoComplete;

    /// <summary>Gets the active world scope, if one is loaded.</summary>
    public WorldScope? ActiveWorld => activeWorld;
    /// <summary>Gets the active level scope, if one is loaded.</summary>
    public LevelScope? ActiveLevel => activeLevel;
    /// <summary>Gets the most recently used save slot index for F6/F9 quick save and load.</summary>
    public int LastSaveSlot => persistence.LastSaveSlot;
    /// <summary>Gets whether the game picker was opened from an active session and can return to it.</summary>
    public bool PickerCanReturn => pickerCanReturn;
    /// <summary>Gets whether <paramref name="state"/> is still the active root state.</summary>
    public bool IsCurrentState(State state) => ReferenceEquals(rootState.Current, state);
    /// <summary>Gets a mutable reference to the attract-loop page sequence across demo playback returns.</summary>
    public ref int AttractSequence => ref attractSequence;

    /// <summary>Unloads any active world and enters the classic <see cref="DemoScreenState"/> attract loop from TITLEPIC.</summary>
    public void ShowDemoScreen() => ShowDemoScreen(false);

    /// <summary>Unloads any active world and enters <see cref="DemoScreenState"/>, optionally advancing past a finished demo.</summary>
    public void ShowDemoScreen(bool advanceAttract)
    {
        BeginWipeIfTransitioning();
        UnloadWorld();
        attractSequence = advanceAttract ? attractSequence + 1 : 0;
        rootState.Current = app.New<DemoScreenState>();
    }

    /// <summary>Binds a custom callback invoked when demo playback finishes or is aborted.</summary>
    public void BindDemoCompleteHandler(Action<DemoCompletionSummary>? handler) => onDemoComplete = handler;

    /// <summary>Completes active demo playback, closing cleanly in <c>-timedemo</c> mode or returning to the title screen.</summary>
    public void FinishDemoPlayback()
    {
        var summary = persistence.CaptureDemoSummary(activeWorld, false);

        if (activeWorld != null)
            log.Info(
                $"DEMO_COMPLETE E{summary.Episode}M{summary.Map} state={summary.GameState} " +
                $"tics={summary.Tics} hp={summary.Health} kills={summary.Kills} rng={summary.RngIndex}");

        if (onDemoComplete != null)
        {
            onDemoComplete(summary);
            return;
        }

        if (options.TimeDemo)
        {
            screen.Close();
            return;
        }

        ShowDemoScreen(true);
    }

    /// <summary>Stops active demo playback early and returns to the bound demo handler or title screen.</summary>
    public void AbortDemoPlayback()
    {
        var summary = persistence.CaptureDemoSummary(activeWorld, true);

        if (onDemoComplete != null)
        {
            onDemoComplete(summary);
            return;
        }

        ShowDemoScreen(true);
    }

    /// <summary>Enters the UDP multiplayer waiting lobby.</summary>
    public void ShowNetLobby()
    {
        UnloadWorld();
        rootState.Current = app.New<NetLobbyState>();
    }

    /// <summary>Starts a synchronized 2..4 player lockstep session from <paramref name="start"/>.</summary>
    public void StartNetGame(NetStartPacket start, int localSlot)
    {
        BeginWipeIfTransitioning();
        UnloadWorld();
        var world = scopes.Scope<WorldScope>(app, "DoomRE net world");
        activeWorld = world;
        var session = world.Get<WorldSession>();
        session.StartNewGame((DoomSkill)start.Skill, start.Episode, start.Map, options);
        session.State.Rules.IsNetGame = true;
        session.State.Rules.Deathmatch = start.Deathmatch;
        session.State.Rules.NoMonsters = (start.RuleFlags & NetStartPacket.FlagNoMonsters) != 0;
        session.State.Rules.FastMonsters = (start.RuleFlags & NetStartPacket.FlagFastMonsters) != 0;
        session.State.Rules.RespawnMonsters = (start.RuleFlags & NetStartPacket.FlagRespawnMonsters) != 0;
        session.State.Totals.ConsolePlayer = localSlot;
        session.State.Totals.DisplayPlayer = localSlot;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
            session.PlayersInGame[i] = i < start.PlayerCount;

        scopes.Run<WorldLoaderScope>(world, static loader => loader.Get<WorldLoader>().Run());
        LoadLevel(start.Episode, start.Map);
    }

    /// <summary>Loads an initial IWAD discovered after startup and refreshes palette, GPU assets, and patch caches.</summary>
    public void LoadInitialIwad(string iwadPath)
    {
        wadContent.Load(iwadPath, options.PwadPaths);
        RefreshWadAssets();
        log.Info($"Loaded {wadContent.Identity.DisplayName} from '{iwadPath}'.");
    }

    /// <summary>Unloads any active world, stops audio, and opens the AlvorKit UI game picker.</summary>
    public void ShowGamePicker() => ShowGamePicker(false);

    /// <summary>Unloads any active world, stops audio, and opens the AlvorKit UI game picker with optional return.</summary>
    public void ShowGamePicker(bool canReturn)
    {
        pickerCanReturn = canReturn;
        UnloadWorld();
        audio.StopAll();
        rootState.Current = app.New<GamePickerState>();
    }

    /// <summary>Switches the active IWAD cleanly, refreshing palettes and UI patch caches, and returns to the title screen.</summary>
    public void SwitchIwad(string iwadPath)
    {
        LoadIwadForSession(iwadPath, []);
        ShowDemoScreen();
    }

    /// <summary>Switches the active IWAD cleanly without transitioning to the attract loop.</summary>
    public void LoadIwadForSession(string iwadPath) => LoadIwadForSession(iwadPath, []);

    /// <summary>Switches the active IWAD and optional PWADs cleanly without transitioning to the attract loop.</summary>
    public void LoadIwadForSession(string iwadPath, IReadOnlyList<string> pwadPaths)
    {
        UnloadWorld();
        audio.ResetForIwadSwitch();
        wadContent.Load(iwadPath, pwadPaths);
        RefreshWadAssets();
        log.Info($"Switched IWAD to {wadContent.Identity.DisplayName} ('{iwadPath}').");
    }

    private void RefreshWadAssets()
    {
        patches.Clear();
        remasterAssets.ReloadForActiveWad();
        presenter.SetPaletteTable(wadContent.Palettes.BuildGpuPaletteTable());
        vulkanAssets.Reload();
    }

    /// <summary>Starts a new world session and loads the initial episode and map.</summary>
    public void StartNewGame(DoomSkill skill, int episode, int map)
    {
        BeginWipeIfTransitioning();
        UnloadWorld();
        var world = scopes.Scope<WorldScope>(app, "DoomRE world");
        activeWorld = world;
        var session = world.Get<WorldSession>();
        session.StartNewGame(skill, episode, map, options);
        scopes.Run<WorldLoaderScope>(world, static loader => loader.Get<WorldLoader>().Run());

        if (!string.IsNullOrWhiteSpace(options.RecordDemo))
            world.Get<WorldDemoRunner>().StartRecording(skill, episode, map, session.State.Totals.ConsolePlayer);

        LoadLevel(episode, map);
    }

    /// <summary>Starts playing a DOOM <c>.lmp</c> demo inside a fresh world scope.</summary>
    public void StartDemoPlayback(WadDemo demo)
    {
        BeginWipeIfTransitioning();
        UnloadWorld();
        var world = scopes.Scope<WorldScope>(app, "DoomRE demo world");
        activeWorld = world;
        var session = world.Get<WorldSession>();
        session.StartNewGame((DoomSkill)demo.Skill, demo.Episode, demo.Map, options);
        session.State.Rules.Deathmatch = demo.Deathmatch;
        session.State.Rules.RespawnMonsters = demo.Respawn;
        session.State.Rules.FastMonsters = demo.Fast;
        session.State.Rules.NoMonsters = demo.NoMonsters;
        session.State.Totals.ConsolePlayer = demo.ConsolePlayer;
        session.State.Totals.DisplayPlayer = demo.ConsolePlayer;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
            session.PlayersInGame[i] = demo.PlayersInGame[i];

        scopes.Run<WorldLoaderScope>(world, static loader => loader.Get<WorldLoader>().Run());
        world.Get<WorldRandom>().Clear();
        world.Get<WorldDemoRunner>().StartPlayback(demo);
        LoadLevel(demo.Episode, demo.Map);
    }

    /// <summary>Saves the active level to save slot <paramref name="slotIndex"/> (0..5) using the map title.</summary>
    public void SaveSlot(int slotIndex) => SaveSlot(slotIndex, null);

    /// <summary>Saves the active level to save slot <paramref name="slotIndex"/> (0..5) with an optional custom description.</summary>
    public void SaveSlot(int slotIndex, string? description)
    {
        if (activeWorld != null && activeLevel != null)
            persistence.SaveSlot(activeWorld, activeLevel, slotIndex, description);
    }

    /// <summary>Loads save slot <paramref name="slotIndex"/> (0..5) into a fresh world and level scope.</summary>
    public void LoadSlot(int slotIndex)
    {
        if (!persistence.TryBeginLoadSlot(slotIndex, out var path, out var skill, out var episode, out var map))
            return;

        StartNewGame((DoomSkill)skill, episode, map);

        if (activeLevel != null)
            persistence.FinishLoadSlot(activeWorld, activeLevel, path);
    }

    /// <summary>Loads <paramref name="episode"/> and <paramref name="map"/> inside the active world scope.</summary>
    public void LoadLevel(int episode, int map)
    {
        if (activeWorld == null)
            throw new InvalidOperationException("Cannot load a level without an active world scope.");

        UnloadLevel();
        var session = activeWorld.Get<WorldSession>();
        session.State.Episode = episode;
        session.State.Map = map;
        session.State.GameState = DoomGameState.Level;

        var mapLump = catalog.GetMapLumpName(wadContent.Identity.Mode, episode, map);
        var descriptor = new LevelDescriptor(episode, map, mapLump);
        var level = scopes.Scope<LevelScope>(activeWorld, $"Level {mapLump}").With(descriptor);
        activeLevel = level;

        scopes.Run<LevelLoaderScope>(level, static loader =>
        {
            loader.Get<LevelLoader>().Run();
            loader.Get<LevelFrontendLoader>().Run();
        });
        rootState.Current = level.New<LevelPlayState>();
    }

    /// <summary>Populates intermission tallies, unloads the level, and enters intermission or finale.</summary>
    public void StartIntermission(int levelTimeTics, bool secretExit)
    {
        if (activeWorld == null)
            return;

        BeginWipe();
        var session = activeWorld.Get<WorldSession>();
        session.State.Totals.SecretExit = secretExit;
        activeWorld.Get<WorldIntermissionRunner>().BeginCompleted(levelTimeTics);
        UnloadLevel();

        if (session.State.GameState == DoomGameState.Finale)
            rootState.Current = activeWorld.New<FinaleState>();
        else rootState.Current = activeWorld.New<IntermissionState>();
    }

    /// <summary>Enters <see cref="FinaleState"/> for the current episode or DOOM II story chapter.</summary>
    public void StartFinale()
    {
        if (activeWorld == null)
            return;

        BeginWipe();
        UnloadLevel();
        var session = activeWorld.Get<WorldSession>();

        if (session.State.GameState != DoomGameState.Finale)
            activeWorld.Get<WorldFinaleRunner>().Start();

        rootState.Current = activeWorld.New<FinaleState>();
    }

    /// <summary>Unloads the active level scope cleanly.</summary>
    public void UnloadLevel()
    {
        if (activeLevel == null)
            return;

        var level = activeLevel;
        activeLevel = null;
        scopes.Run<LevelLoaderScope>(level, static loader =>
        {
            loader.Get<LevelFrontendUnloader>().Run();
            loader.Get<LevelUnloader>().Run();
        });
        scopes.End(level);
    }

    /// <summary>Unloads the active level and world scopes cleanly, flushing any active <c>-record</c> demo file.</summary>
    public void UnloadWorld()
    {
        if (activeWorld != null)
            persistence.FlushRecordedDemo(activeWorld);

        UnloadLevel();

        if (activeWorld == null)
            return;

        var world = activeWorld;
        activeWorld = null;
        scopes.Run<WorldLoaderScope>(world, static loader =>
        {
            loader.Get<WorldFrontendUnloader>().Run();
            loader.Get<WorldUnloader>().Run();
        });
        scopes.End(world);
    }

    /// <summary>Starts the vertical screen-melt wipe appropriate for the active renderer mode.</summary>
    public void BeginWipe()
    {
        if (settings.RenderMode == DoomRenderMode.Modern)
            screenWipe.BeginTimelineOnly();
        else screenWipe.Begin(frameBuffer.Pixels);
    }

    private void BeginWipeIfTransitioning()
    {
        if (rootState.Current is DemoScreenState or LevelPlayState or IntermissionState or FinaleState)
            BeginWipe();
    }
}

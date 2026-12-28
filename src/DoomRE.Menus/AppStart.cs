namespace DoomRE;

/// <summary>Owns application startup, symmetric teardown registration, save bindings, and entry state activation.</summary>
[App]
public class AppStart(
    RootScreen screen,
    RootState rootState,
    RootUnload unload,
    RootPerf perf,
    InjectorScopeGraph scopes,
    AppScope app,
    AppWadContent wadContent,
    AppInstallation installation,
    AppLaunchOptions options,
    AppSavePaths savePaths,
    NetLockstepSession net,
    ClassicMenuOverlay menu,
    AppDoomMenuHost doomMenuHost,
    AppDoomUiTextures doomUiTextures,
    DoomPerfSection perfSection,
    AppWorldLifecycle lifecycle)
{
    /// <summary>Runs <see cref="AppLoaderScope"/>, registers teardown, and opens the picker, game, or missing-WAD screen.</summary>
    public void Run()
    {
        var showPicker = installation.ShouldShowGamePicker(options);

        if (!Initialize(!showPicker) && !showPicker)
        {
            rootState.Current = app.New<MissingWadState>();
            return;
        }

        if (showPicker)
        {
            lifecycle.ShowGamePicker(false);
            return;
        }

        EnterGame();
    }

    /// <summary>Loads app services, binds save handlers, registers clean teardown, and reveals the window.</summary>
    public bool Initialize() => Initialize(true);

    /// <summary>Loads app services, binds save handlers, registers clean teardown, and reveals the window.</summary>
    public bool Initialize(bool loadIwad)
    {
        scopes.Run<AppLoaderScope>(app, loader =>
        {
            loader.Get<AppLoader>().Run(loadIwad);
            loader.Get<AppFrontendLoader>().Run();
        });
        menu.BindSaveHandlers((slot, desc) => lifecycle.SaveSlot(slot, desc), lifecycle.LoadSlot, savePaths.ReadSlotLabel);
        perf.AddSection(perfSection);
        unload.Add(() =>
        {
            perf.RemoveSection(perfSection);
            net.Close();
            doomMenuHost.Destroy();
            doomUiTextures.Clear();
            lifecycle.UnloadWorld();
            scopes.Run<AppLoaderScope>(app, static loader =>
            {
                loader.Get<AppFrontendUnloader>().Run();
                loader.Get<AppUnloader>().Run();
            });
            scopes.End(app);
        });

        screen.IsVisible = true;
        return wadContent.IsLoaded;
    }

    /// <summary>Enters the requested title screen, multiplayer lobby, demo playback, or warped map.</summary>
    public void EnterGame()
    {
        if (options.HostPlayerCount >= 2)
        {
            byte flags = 0;

            if (options.NoMonsters)
                flags |= NetStartPacket.FlagNoMonsters;

            if (options.FastMonsters)
                flags |= NetStartPacket.FlagFastMonsters;

            if (options.RespawnMonsters)
                flags |= NetStartPacket.FlagRespawnMonsters;

            var start = new NetStartPacket(
                (byte)options.HostPlayerCount,
                (byte)options.Skill,
                (byte)(options.WarpEpisode ?? 1),
                (byte)(options.WarpMap ?? 1),
                (byte)options.Deathmatch,
                flags);
            net.StartHost(options.Port, options.HostPlayerCount, start, options.ExtraTic);
            lifecycle.ShowNetLobby();
        }
        else if (!string.IsNullOrWhiteSpace(options.JoinAddress))
        {
            net.StartClient(options.JoinAddress, options.Port, options.ExtraTic);
            lifecycle.ShowNetLobby();
        }
        else if (!string.IsNullOrWhiteSpace(options.PlayDemo) && TryLoadDemo(options.PlayDemo, out var demo))
            lifecycle.StartDemoPlayback(demo);
        else if (options.WarpMap.HasValue)
            lifecycle.StartNewGame((DoomSkill)options.Skill, options.WarpEpisode ?? 1, options.WarpMap.Value);
        else lifecycle.ShowDemoScreen();
    }

    private bool TryLoadDemo(string name, out WadDemo demo)
    {
        if (File.Exists(name))
        {
            demo = WadDemo.Parse(File.ReadAllBytes(name));
            return true;
        }

        var lump = wadContent.Archive.FindLump(Path.GetFileNameWithoutExtension(name));

        if (lump >= 0)
        {
            demo = WadDemo.Parse(wadContent.Archive.GetBytes(lump));
            return true;
        }

        demo = null!;
        return false;
    }
}

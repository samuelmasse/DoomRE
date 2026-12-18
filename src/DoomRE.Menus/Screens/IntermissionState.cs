namespace DoomRE;

/// <summary>End-of-level intermission screen (<c>wi_stuff.c</c>) driven by <see cref="WorldIntermissionRunner"/>.</summary>
[World]
public class IntermissionState(
    RootUi ui,
    AppLaunchOptions options,
    AppWadContent wadContent,
    AppUserSettings settings,
    AppControls controls,
    AppPatchCache patches,
    AppDoomText doomText,
    AppFrameBuffer frameBuffer,
    AppScreenWipe screenWipe,
    AppVulkanPresenter presenter,
    AppModernWipe modernWipe,
    AppAudio audio,
    NetLockstepSession net,
    AppWorldLifecycle lifecycle,
    ClassicMenuOverlay menu,
    AppDoomMenuHost doomMenuHost,
    WorldSession session,
    WorldSimulationClock simClock,
    WorldDemoRunner demoRunner,
    WorldIntermissionRunner runner,
    IntermissionBackdrop backdrop,
    IntermissionScoreboard scoreboard,
    IntermissionModernRenderer modernRenderer) : State
{
    private static readonly Vec2i[][] EpisodeNodes =
    [
        [(185, 164), (148, 143), (69, 122), (209, 102), (116, 89), (166, 55), (71, 56), (135, 29), (71, 24)],
        [(254, 25), (97, 50), (188, 64), (128, 78), (214, 92), (133, 130), (208, 136), (148, 140), (235, 158)],
        [(156, 168), (48, 154), (174, 95), (265, 75), (130, 48), (279, 23), (198, 48), (140, 25), (281, 136)],
    ];

    private readonly DoomTicCmd[] ticCmds = new DoomTicCmd[WorldSession.MaxPlayers];
    private FixedStepClock clock = new(1.0 / WorldSession.TicRate, 0.25, 64);
    private InputContextLease shortcutsLease;
    private InputContextLease screensLease;
    private InputContextLease demoLease;
    private bool pendingAdvance;
    private WorldIntermissionStage lastStage;

    /// <inheritdoc />
    public override void Load()
    {
        clock.Reset();
        pendingAdvance = false;
        lastStage = runner.Stage;
        SyncLeases();
        backdrop.InitAnimations(runner.BackgroundTicks);
        audio.PlayMusic(wadContent.Identity.Mode == DoomGameMode.Commercial ? "D_DM2INT" : "D_INTER", true);
        simClock.BindStepHandler(StepBridgeTick);
    }

    /// <inheritdoc />
    public override void Unload()
    {
        shortcutsLease.Dispose();
        screensLease.Dispose();
        demoLease.Dispose();
        doomMenuHost.Hide();
        simClock.ClearStepHandler(StepBridgeTick);
    }

    /// <inheritdoc />
    public override void Update(double delta)
    {
        audio.Update(delta);
        SyncLeases();

        if (menu.HandleInput(true))
        {
            if (!lifecycle.IsCurrentState(this))
                return;

            SyncLeases();
            doomMenuHost.Sync(true);
            return;
        }

        if (!lifecycle.IsCurrentState(this))
            return;

        SyncLeases();
        doomMenuHost.Sync(true);

        if (demoRunner.IsPlaying && !menu.IsOpen && DemoPlaybackControls.HandleActions(controls, simClock, lifecycle, out _))
            return;

        if (!demoRunner.IsPlaying && !menu.IsOpen && controls.ScreenContinue.WasPressed && ui.Mouse.Hovered == default)
            pendingAdvance = true;

        var timeDemo = demoRunner.IsPlaying && options.TimeDemo;
        var paused = simClock.IsPaused || simClock.Speed <= 0.0001f;
        var steps = timeDemo ? options.DemoSpeed : (paused ? 0 : clock.Accumulate(delta, simClock.Speed));

        for (var i = 0; i < steps; i++)
        {
            menu.Tick();

            if (screenWipe.IsActive)
            {
                screenWipe.Tick(timeDemo ? 64 : 1);

                if (!timeDemo)
                    continue;
            }

            if (StepOneTic())
                return;
        }
    }

    /// <inheritdoc />
    public override void Render()
    {
        if (settings.RenderMode == DoomRenderMode.Modern)
        {
            modernRenderer.Draw();

            if (screenWipe.IsActive)
                modernWipe.DrawOverlay(clock.Fraction);
            else modernWipe.CaptureCurrentFrame();

            doomMenuHost.Sync(true);
            return;
        }

        doomMenuHost.Hide();
        frameBuffer.Clear(0);
        backdrop.DrawBackground();

        if (runner.Stage == WorldIntermissionStage.StatCount)
            DrawStats();
        else DrawShowNextLocation();

        if (screenWipe.IsActive)
            screenWipe.CompositeOnto(frameBuffer.Pixels);

        menu.Draw();
        presenter.Present(frameBuffer.Pixels, 0, settings.GammaLevel, AppVulkanPresenter.ClassicDisplayAspect);
    }

    private bool StepBridgeTick()
    {
        if (screenWipe.IsActive)
            screenWipe.Tick(64);

        return !StepOneTic();
    }

    private bool StepOneTic()
    {
        if (!TryAcquireTicCmds(out var shouldAbort))
            return shouldAbort;

        runner.Tick(ticCmds);

        if (runner.Stage != lastStage)
        {
            lastStage = runner.Stage;

            if (runner.Stage == WorldIntermissionStage.ShowNextLoc)
                backdrop.InitAnimations(runner.BackgroundTicks);
        }

        backdrop.UpdateAnimations(runner.BackgroundTicks, runner.Stage);
        PlayCue(runner.ConsumeSound());

        if (session.State.GameState == DoomGameState.Finale)
        {
            lifecycle.StartFinale();
            return true;
        }

        if (session.State.PendingAction == DoomGameAction.WorldDone)
        {
            session.State.PendingAction = DoomGameAction.None;
            lifecycle.BeginWipe();
            var nextMap = session.Intermission.Summary.NextMapIndex + 1;
            lifecycle.LoadLevel(session.State.Episode, nextMap > 0 ? nextMap : session.State.Map + 1);
            return true;
        }

        return false;
    }

    private bool TryAcquireTicCmds(out bool shouldAbort)
    {
        shouldAbort = false;
        ticCmds.AsSpan().Clear();

        if (net.IsActive && net.IsStarted)
        {
            net.Poll();
            var localCmd = pendingAdvance ? new DoomTicCmd { Buttons = DoomTicCmd.BtUse } : default;
            pendingAdvance = false;
            var tic = session.State.Totals.GameTic;
            net.SubmitLocalTic(tic, localCmd);
            return net.TryConsumeTic(tic, ticCmds);
        }

        if (demoRunner.IsPlaying)
        {
            if (demoRunner.TryReadNextTic(ticCmds))
                return true;

            lifecycle.FinishDemoPlayback();
            shouldAbort = true;
            return false;
        }

        if (pendingAdvance)
        {
            pendingAdvance = false;
            ticCmds[session.State.Totals.ConsolePlayer] = new() { Buttons = DoomTicCmd.BtUse };
        }

        if (demoRunner.IsRecording)
            demoRunner.RecordTic(ticCmds, session.PlayersInGame);

        return true;
    }

    private void PlayCue(DoomSfxId sfx)
    {
        if (sfx == DoomSfxId.sfx_None)
            return;

        var info = DoomInfoCatalog.GetSfx(sfx);

        if (!string.IsNullOrEmpty(info.Name))
            audio.PlayGlobalSfx($"DS{info.Name.ToUpperInvariant()}", info.Priority);
    }

    private void DrawStats()
    {
        var summary = session.Intermission.Summary;
        DrawLevelNameHeader(summary.LastMapIndex, "WIF");

        if (session.State.Rules.IsNetGame)
        {
            if (session.State.Rules.Deathmatch != 0)
                scoreboard.DrawDeathmatchStats();
            else scoreboard.DrawNetgameStats(runner);

            return;
        }

        DrawPatch("WIOSTK", 50, 50);
        backdrop.DrawPercent(270, 50, runner.DisplayKills);
        DrawPatch("WIOSTI", 50, 82);
        backdrop.DrawPercent(270, 82, runner.DisplayItems);
        DrawPatch("WISCRT2", 50, 114);
        backdrop.DrawPercent(270, 114, runner.DisplaySecrets);
        DrawPatch("WITIME", 16, 168);
        backdrop.DrawTime(144, 168, runner.DisplayTimeSeconds);

        if (summary.EpisodeIndex < 3 || wadContent.Identity.Mode == DoomGameMode.Commercial)
        {
            DrawPatch("WIPAR", 176, 168);
            backdrop.DrawTime(304, 168, runner.DisplayParSeconds);
        }
    }

    private void DrawShowNextLocation()
    {
        var summary = session.Intermission.Summary;

        if (wadContent.Identity.Mode != DoomGameMode.Commercial && summary.EpisodeIndex < 3)
        {
            var nodes = EpisodeNodes[summary.EpisodeIndex];
            var last = summary.LastMapIndex == 8 ? summary.NextMapIndex - 1 : summary.LastMapIndex;

            for (var i = 0; i <= last && i < nodes.Length; i++)
                DrawPatch("WISPLAT", nodes[i].X, nodes[i].Y);

            if (summary.DidSecret && nodes.Length > 8)
                DrawPatch("WISPLAT", nodes[8].X, nodes[8].Y);

            if ((runner.ShowNextPointer || runner.Stage == WorldIntermissionStage.NoState)
                && summary.NextMapIndex >= 0 && summary.NextMapIndex < nodes.Length)
            {
                var pt = nodes[summary.NextMapIndex];
                DrawPatch(pt.X < 250 ? "WIURH0" : "WIURH1", pt.X, pt.Y);
            }
        }

        if (summary.NextMapIndex >= 0)
        {
            DrawPatch("WIENTER", 98, 2);
            DrawLevelPatch(summary.NextMapIndex, 22);
        }
    }

    private void DrawLevelNameHeader(int mapIndex, string suffixPatch)
    {
        DrawLevelPatch(mapIndex, 2);
        DrawPatch(suffixPatch, 108, 22);
    }

    private void DrawLevelPatch(int mapIndex, int y)
    {
        var summary = session.Intermission.Summary;
        var name = wadContent.Identity.Mode == DoomGameMode.Commercial
            ? $"CWILV{mapIndex:00}"
            : $"WILV{summary.EpisodeIndex}{mapIndex}";
        var patch = patches.TryGet(name);

        if (patch != null)
            frameBuffer.DrawPatch(patch, ((AppFrameBuffer.DefaultWidth - patch.Width) / 2, y));
        else
        {
            var fallback = wadContent.Identity.Mode == DoomGameMode.Commercial
                ? $"MAP{mapIndex + 1:00}"
                : $"E{summary.EpisodeIndex + 1}M{mapIndex + 1}";
            doomText.DrawCenteredText(y, fallback);
        }
    }

    private void DrawPatch(string name, int x, int y)
    {
        var p = patches.TryGet(name);

        if (p != null)
            frameBuffer.DrawPatch(p, (x, y));
    }

    private void SyncLeases()
    {
        if (!shortcutsLease.IsActive)
            shortcutsLease = controls.MenuShortcutsContext.Acquire();

        var wantScreens = !menu.IsOpen && !demoRunner.IsPlaying;

        if (wantScreens && !screensLease.IsActive)
            screensLease = controls.ScreensContext.Acquire();
        else if (!wantScreens && screensLease.IsActive)
            screensLease.Dispose();

        var wantDemo = !menu.IsOpen && demoRunner.IsPlaying;

        if (wantDemo && !demoLease.IsActive)
            demoLease = controls.DemoPlaybackContext.Acquire();
        else if (!wantDemo && demoLease.IsActive)
            demoLease.Dispose();
    }
}

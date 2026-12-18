namespace DoomRE;

/// <summary>Active gameplay state stepping <see cref="LevelSimulation"/> at 35 Hz with HUD, automap, cheats, menu, and wipes.</summary>
[Level]
public class LevelPlayState(
    RootKeyboard keyboard,
    RootPerf perf,
    AppLaunchOptions options,
    AppUserSettings settings,
    AppControls controls,
    AppFrameBuffer frameBuffer,
    AppScreenWipe screenWipe,
    AppVulkanPresenter presenter,
    AppAudio audio,
    NetLockstepSession net,
    AppWorldLifecycle lifecycle,
    ClassicMenuOverlay menu,
    AppDoomMenuHost doomMenuHost,
    WorldSession session,
    WorldSimulationClock simClock,
    WorldDemoRunner demoRunner,
    LevelSimulation simulation,
    LevelBspRenderer bspRenderer,
    LevelModernFrame modernFrame,
    LevelRenderSnapshot renderSnapshot,
    LevelInput levelInput,
    LevelAudioDriver audioDriver,
    LevelStatusBar statusBar,
    LevelHudOverlay hudOverlay,
    LevelAutomap automap,
    LevelCheatEngine cheats,
    LevelPlayChat chat) : State
{
    private readonly DoomTicCmd[] ticCmds = new DoomTicCmd[WorldSession.MaxPlayers];
    private FixedStepClock clock = new(1.0 / WorldSession.TicRate, 0.25, 64);
    private ContextLeases leases;
    private bool mouseCaptured;

    /// <inheritdoc />
    public override void Load()
    {
        clock.Reset();
        SyncContextLeases();
        UpdateMouseCapture();
        audioDriver.StartLevelMusic();
        simClock.BindStepHandler(StepBridgeTick);
    }

    /// <inheritdoc />
    public override void Unload()
    {
        leases.DisposeAll();
        doomMenuHost.Hide();
        simClock.ClearStepHandler(StepBridgeTick);
        levelInput.SetMouseCapture(false);
    }

    /// <inheritdoc />
    public override void Update(double delta)
    {
        audio.Update(delta);
        SyncContextLeases();

        if (chat.IsComposing)
        {
            chat.HandleInput();
            UpdateMouseCapture();
        }
        else
        {
            var menuConsumed = menu.HandleInput(true);

            if (!lifecycle.IsCurrentState(this))
                return;

            if (menu.TryConsumeRenderToggleNotice())
                hudOverlay.ShowMessage(settings.RenderMode == DoomRenderMode.Modern ? "MODERN RENDERER" : "CLASSIC RENDERER");

            doomMenuHost.Sync(true);
            UpdateMouseCapture();

            if (!menuConsumed && !menu.IsOpen)
            {
                if (demoRunner.IsPlaying)
                {
                    if (DemoPlaybackControls.HandleActions(controls, simClock, lifecycle, out var newSpeed))
                        return;

                    if (newSpeed.HasValue)
                        session.Players[session.State.Totals.DisplayPlayer].Data.Message = $"PLAYBACK SPEED: {newSpeed.Value:0}X";
                }

                HandleGameplayUiKeys();
            }
        }

        SyncContextLeases();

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

            if (menu.IsOpen && !session.State.Rules.IsNetGame)
                continue;

            if (!StepOneTic())
                return;

            if (HandlePendingAction())
                return;
        }
        renderSnapshot.SubTicYawOffset = AllowSubTicYaw() ? levelInput.PeekSubTicYawOffset() : 0;
    }

    /// <inheritdoc />
    public override void Render()
    {
        var displayIdx = session.State.Totals.DisplayPlayer;
        var player = session.Players[displayIdx];

        if (settings.RenderMode == DoomRenderMode.Modern)
        {
            modernFrame.Render(player, displayIdx, ComputeInterpAlpha(), AllowSubTicYaw(), chat.ActiveText);
            doomMenuHost.Sync(true);
            return;
        }

        doomMenuHost.Hide();
        var blocks = settings.ScreenBlocks;
        frameBuffer.Clear(0);

        if (automap.IsActive)
            automap.Draw(player);
        else
        {
            hudOverlay.DrawViewportBorder(blocks);
            bspRenderer.RenderPlayerView(player, blocks);
        }

        if (blocks <= 10)
            statusBar.Draw(player);

        hudOverlay.DrawOverlay(automap.IsActive, chat.ActiveText);

        if (screenWipe.IsActive)
            screenWipe.CompositeOnto(frameBuffer.Pixels);

        menu.Draw();
        var paletteIdx = LevelHudOverlay.ComputePaletteIndex(player);
        presenter.Present(frameBuffer.Pixels, paletteIdx, settings.GammaLevel, AppVulkanPresenter.ClassicDisplayAspect);
    }

    private float ComputeInterpAlpha()
    {
        var frozen = (demoRunner.IsPlaying && options.TimeDemo)
            || simClock.IsPaused
            || simClock.Speed <= 0.0001f
            || session.State.IsPaused
            || (menu.IsOpen && !session.State.Rules.IsNetGame);
        return frozen ? 1f : clock.Fraction;
    }

    private bool AllowSubTicYaw() =>
        !demoRunner.IsPlaying
        && !net.IsActive
        && !menu.IsOpen
        && !automap.IsActive
        && !chat.IsComposing
        && !perf.IsCapturingInput
        && !session.State.IsPaused
        && !simClock.IsPaused
        && session.State.Totals.DisplayPlayer == session.State.Totals.ConsolePlayer
        && session.Players[session.State.Totals.ConsolePlayer].Data.Combat.LifeState == DoomPlayerState.Live;

    private void HandleGameplayUiKeys()
    {
        var player = session.Players[session.State.Totals.ConsolePlayer];
        levelInput.PollFrameEdges();

        if (demoRunner.IsRecording && controls.StopDemoRecord.WasPressed)
        {
            lifecycle.ShowDemoScreen();
            return;
        }

        automap.HandleInput(controls, player);

        if (!demoRunner.IsPlaying && !demoRunner.IsRecording)
            cheats.ProcessText(keyboard.Text, player);

        if (cheats.TryConsumeWarp(out var ep, out var mp))
        {
            lifecycle.BeginWipe();
            lifecycle.LoadLevel(ep, mp);
            return;
        }

        if (!automap.IsActive)
        {
            var sizeStep = controls.ScreenSize.DigitalStep;

            if (sizeStep != 0)
                settings.ScreenBlocks += sizeStep;
        }

        HandleGameplayHotkeys();
    }

    private void HandleGameplayHotkeys()
    {
        if (controls.QuickSave.WasPressed) lifecycle.SaveSlot(lifecycle.LastSaveSlot);
        else if (controls.QuickLoad.WasPressed) { lifecycle.LoadSlot(lifecycle.LastSaveSlot); return; }

        if (controls.SpyNext.WasPressed && session.State.Rules.IsNetGame && session.State.Rules.Deathmatch == 0)
            CycleSpyPlayer();

        if (session.State.Rules.IsNetGame && controls.Chat.WasPressed) { chat.BeginCompose(); return; }
        if (controls.PauseGame.WasPressed) session.State.IsPaused = !session.State.IsPaused;
    }

    private bool StepOneTic()
    {
        ticCmds.AsSpan().Clear();

        if (net.IsActive && net.IsStarted)
        {
            net.Poll();
            chat.DrainIncoming();
            var localIdx = session.State.Totals.ConsolePlayer;
            var localCmd = chat.IsComposing || perf.IsCapturingInput
                ? new DoomTicCmd { Consistancy = simulation.ComputeConsistancy(localIdx) }
                : levelInput.SampleTicCmd(simulation.ComputeConsistancy(localIdx), session.Players[localIdx]);
            var tic = session.State.Totals.GameTic;
            net.SubmitLocalTic(tic, localCmd);
            if (!net.TryConsumeTic(tic, ticCmds)) return true;
            net.VerifyConsistency(tic, ticCmds, simulation.ComputeConsistancy);
        }
        else if (demoRunner.IsPlaying)
        {
            if (!demoRunner.TryReadNextTic(ticCmds)) { lifecycle.FinishDemoPlayback(); return false; }
        }
        else
        {
            var localIdx = session.State.Totals.ConsolePlayer;
            ticCmds[localIdx] = perf.IsCapturingInput
                ? new DoomTicCmd { Consistancy = simulation.ComputeConsistancy(localIdx) }
                : levelInput.SampleTicCmd(simulation.ComputeConsistancy(localIdx), session.Players[localIdx]);
            if (demoRunner.IsRecording) demoRunner.RecordTic(ticCmds, session.PlayersInGame);
        }

        renderSnapshot.CaptureBeforeTick();
        simulation.Tick(ticCmds);

        if (!demoRunner.IsPlaying && !net.IsActive)
        {
            var local = session.Players[session.State.Totals.ConsolePlayer];
            var mouseYaw = levelInput.ConsumeLastMouseTurnBam();

            if (mouseYaw != 0 && local.Data.Combat.LifeState == DoomPlayerState.Live)
                renderSnapshot.ApplyCommittedMouseYaw(local.Data.MobjSlot, mouseYaw);
        }

        audioDriver.PumpEvents();

        var player = session.Players[session.State.Totals.DisplayPlayer];
        statusBar.Tick(player);
        hudOverlay.Tick(player);
        return true;
    }

    private void CycleSpyPlayer()
    {
        var cur = session.State.Totals.DisplayPlayer;

        for (var i = 1; i <= WorldSession.MaxPlayers; i++)
        {
            var next = (cur + i) % WorldSession.MaxPlayers;

            if (session.PlayersInGame[next])
            {
                session.State.Totals.DisplayPlayer = next;
                return;
            }
        }
    }

    private bool HandlePendingAction()
    {
        var action = session.State.PendingAction;

        if (action == DoomGameAction.None)
            return false;

        session.State.PendingAction = DoomGameAction.None;

        if (action == DoomGameAction.LoadLevel)
        {
            lifecycle.BeginWipe();
            lifecycle.LoadLevel(session.State.Episode, session.State.Map);
            return true;
        }

        if (action == DoomGameAction.Completed)
        {
            lifecycle.StartIntermission(simulation.LevelTime, session.State.Totals.SecretExit);
            return true;
        }

        return false;
    }

    private bool StepBridgeTick()
    {
        if (screenWipe.IsActive)
            screenWipe.Tick(64);

        var wasPaused = session.State.IsPaused;
        session.State.IsPaused = false;
        var stepped = StepOneTic();
        session.State.IsPaused = wasPaused;

        if (!stepped)
            return false;

        HandlePendingAction();
        return true;
    }

    private void UpdateMouseCapture()
    {
        var wantCapture = !menu.IsOpen && !automap.IsActive && !demoRunner.IsPlaying && !chat.IsComposing && !perf.IsCapturingInput;

        if (wantCapture != mouseCaptured)
        {
            mouseCaptured = wantCapture;
            levelInput.SetMouseCapture(wantCapture);
        }
    }

    private void SyncContextLeases()
    {
        var playing = !menu.IsOpen && !chat.IsComposing && !perf.IsCapturingInput;
        SetLease(ref leases.MenuShortcuts, controls.MenuShortcutsContext, !chat.IsComposing && !perf.IsCapturingInput);
        SetLease(ref leases.Gameplay, controls.GameplayContext, playing);
        SetLease(ref leases.Automap, controls.AutomapContext, playing && automap.IsActive);
        SetLease(ref leases.AutomapPan, controls.AutomapPanContext, playing && automap.IsActive && !automap.IsFollow);
        SetLease(ref leases.DemoPlayback, controls.DemoPlaybackContext, playing && demoRunner.IsPlaying);
        SetLease(ref leases.TextEntry, controls.Actions.TextEntryContext, chat.IsComposing);
    }

    private static void SetLease(ref InputContextLease lease, InputContext context, bool active)
    {
        if (active && !lease.IsActive)
            lease = context.Acquire();
        else if (!active && lease.IsActive)
            lease.Dispose();
    }

    private struct ContextLeases
    {
        public InputContextLease MenuShortcuts;
        public InputContextLease Gameplay;
        public InputContextLease Automap;
        public InputContextLease AutomapPan;
        public InputContextLease DemoPlayback;
        public InputContextLease TextEntry;

        public void DisposeAll()
        {
            MenuShortcuts.Dispose();
            Gameplay.Dispose();
            Automap.Dispose();
            AutomapPan.Dispose();
            DemoPlayback.Dispose();
            TextEntry.Dispose();
        }
    }
}

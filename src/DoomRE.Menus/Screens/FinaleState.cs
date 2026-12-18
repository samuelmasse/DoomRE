namespace DoomRE;

/// <summary>Episode and game finale screen (<c>f_finale.c</c>) driven by <see cref="WorldFinaleRunner"/>.</summary>
[World]
public class FinaleState(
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
    AppAudio audio,
    AppWorldLifecycle lifecycle,
    ClassicMenuOverlay menu,
    AppDoomMenuHost doomMenuHost,
    WorldSession session,
    WorldSimulationClock simClock,
    WorldDemoRunner demoRunner,
    WorldFinaleRunner runner,
    FinaleModernRenderer modernRenderer) : State
{
    private readonly DoomTicCmd[] ticCmds = new DoomTicCmd[WorldSession.MaxPlayers];
    private FixedStepClock clock = new(1.0 / WorldSession.TicRate, 0.25, 64);
    private InputContextLease shortcutsLease;
    private InputContextLease screensLease;
    private InputContextLease demoLease;
    private bool pendingAdvance;

    /// <inheritdoc />
    public override void Load()
    {
        clock.Reset();
        pendingAdvance = false;
        SyncLeases();
        var track = runner.ConsumeMusic() ?? (wadContent.Identity.Mode == DoomGameMode.Commercial ? "D_READ_M" : "D_VICTOR");
        audio.PlayMusic(track, true);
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
            HandleInteractiveInput();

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
            modernRenderer.Render(clock.Fraction);
            return;
        }

        doomMenuHost.Hide();
        frameBuffer.Clear(0);

        if (runner.Stage == 0)
            DrawTypewriter();
        else if (runner.Stage == 1)
            DrawDoom1Ending();
        else DrawCastCall();

        if (screenWipe.IsActive)
            screenWipe.CompositeOnto(frameBuffer.Pixels);

        menu.Draw();
        presenter.Present(frameBuffer.Pixels, 0, settings.GammaLevel, AppVulkanPresenter.ClassicDisplayAspect);
    }

    private void HandleInteractiveInput()
    {
        if (runner.Stage == 2)
        {
            runner.TriggerCastDeath();
            PlayCue(runner.ConsumeSound());
            return;
        }

        if (runner.Stage == 1)
        {
            lifecycle.ShowDemoScreen();
            return;
        }

        pendingAdvance = true;
    }

    private bool StepBridgeTick()
    {
        if (screenWipe.IsActive)
            screenWipe.Tick(64);

        return !StepOneTic();
    }

    private bool StepOneTic()
    {
        ticCmds.AsSpan().Clear();

        if (demoRunner.IsPlaying)
        {
            if (!demoRunner.TryReadNextTic(ticCmds))
            {
                lifecycle.FinishDemoPlayback();
                return true;
            }
        }
        else
        {
            if (pendingAdvance)
            {
                pendingAdvance = false;
                ticCmds[session.State.Totals.ConsolePlayer] = new() { Buttons = DoomTicCmd.BtUse };
            }

            if (demoRunner.IsRecording)
                demoRunner.RecordTic(ticCmds, session.PlayersInGame);
        }

        runner.Tick(ticCmds);

        if (runner.ConsumeWipe())
            lifecycle.BeginWipe();

        var track = runner.ConsumeMusic();

        if (track != null)
            audio.PlayMusic(track, true);

        PlayCue(runner.ConsumeSound());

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

    private void PlayCue(DoomSfxId sfx)
    {
        if (sfx == DoomSfxId.sfx_None)
            return;

        var info = DoomInfoCatalog.GetSfx(sfx);

        if (!string.IsNullOrEmpty(info.Name))
            audio.PlayGlobalSfx($"DS{info.Name.ToUpperInvariant()}", info.Priority);
    }

    private void DrawTypewriter()
    {
        var flat = patches.TryGetFlat(runner.FlatName);

        if (flat != null)
            frameBuffer.TileFlat(flat, Vec2i.Zero, frameBuffer.Size);

        var chars = Math.Max(0, (runner.Count - 10) / 3);
        doomText.DrawMultilineText(10, 10, runner.StoryText, chars, 11);
    }

    private void DrawDoom1Ending()
    {
        if (session.State.Episode == 3)
        {
            DrawBunnyScroll();
            return;
        }

        var name = session.State.Episode switch
        {
            1 => wadContent.Identity.Mode == DoomGameMode.Retail ? "CREDIT" : "HELP2",
            2 => "VICTORY2",
            _ => "ENDPIC",
        };
        var patch = patches.TryGet(name) ?? patches.TryGet("CREDIT");

        if (patch != null)
            frameBuffer.DrawPatch(patch, Vec2i.Zero);
    }

    private void DrawBunnyScroll()
    {
        var scroll = Math.Clamp(320 - Math.Max(0, runner.Count - 230) / 2, 0, 320);
        var p1 = patches.TryGet("PFUB1");
        var p2 = patches.TryGet("PFUB2");

        if (p2 != null)
            frameBuffer.DrawPatch(p2, (-scroll, 0));

        if (p1 != null)
            frameBuffer.DrawPatch(p1, (320 - scroll, 0));

        if (runner.Count >= 1130)
        {
            var stampIdx = runner.Count < 1180 ? 0 : Math.Clamp((runner.Count - 1180) / 5, 0, 6);
            var endPatch = patches.TryGet($"END{stampIdx}");

            if (endPatch != null)
                frameBuffer.DrawPatch(endPatch, (108, 68));
        }
    }

    private void DrawCastCall()
    {
        var bg = patches.TryGet("BOSSBACK");

        if (bg != null)
            frameBuffer.DrawPatch(bg, Vec2i.Zero);

        var st = DoomInfoCatalog.GetState(runner.CastState);
        var def = wadContent.Sprites.FindSprite(DoomInfoCatalog.GetSpriteName(st.Sprite));

        if (def != null)
        {
            var frameIdx = st.Frame & DoomStateDef.FrameMask;

            if ((uint)frameIdx < (uint)def.FrameCount)
            {
                var frame = def.GetFrame(frameIdx);
                var patchIdx = frame.GetPatch(0);

                if (patchIdx >= 0)
                {
                    var patch = wadContent.Sprites.GetPatch(patchIdx);

                    if (frame.IsFlipped(0))
                        frameBuffer.DrawPatchFlipped(patch, (160, 170));
                    else frameBuffer.DrawPatch(patch, (160, 170));
                }
            }
        }

        doomText.DrawCenteredText(180, runner.CastName);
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

namespace DoomRE;

/// <summary>Classic DOOM attract loop (<c>GS_DEMOSCREEN</c>) cycling TITLEPIC, CREDIT, HELP, and demo playback.</summary>
[App]
public class DemoScreenState(
    RootUi ui,
    AppWadContent wadContent,
    AppUserSettings settings,
    AppControls controls,
    AppPatchCache patches,
    AppFrameBuffer frameBuffer,
    AppScreenWipe screenWipe,
    AppVulkanPresenter presenter,
    AppModern2DRenderer modern2D,
    AppModernWipe modernWipe,
    AppAudio audio,
    AppWorldLifecycle lifecycle,
    ClassicMenuOverlay menu,
    AppDoomMenuHost doomMenuHost) : State
{
    private const int TitleDurationTics = 170;
    private const int CommercialTitleTics = 385;
    private const int PageDurationTics = 200;

    private FixedStepClock clock = new(1.0 / WorldSession.TicRate);
    private InputContextLease shortcutsLease;
    private InputContextLease screensLease;
    private int pageTimer;
    private string activePage = "TITLEPIC";

    /// <inheritdoc />
    public override void Load()
    {
        clock.Reset();
        SyncLeases();
        var count = GetSequenceLength();
        lifecycle.AttractSequence = ((lifecycle.AttractSequence % count) + count) % count;

        if ((lifecycle.AttractSequence & 1) == 1)
            lifecycle.AttractSequence = (lifecycle.AttractSequence + 1) % count;

        ApplyCurrentPage();
    }

    /// <inheritdoc />
    public override void Unload()
    {
        shortcutsLease.Dispose();
        screensLease.Dispose();
        doomMenuHost.Hide();
    }

    /// <inheritdoc />
    public override void Update(double delta)
    {
        audio.Update(delta);
        SyncLeases();

        var menuConsumed = menu.HandleInput(false);

        if (!lifecycle.IsCurrentState(this))
            return;

        if (!menuConsumed && !menu.IsOpen && controls.ScreenContinue.WasPressed && ui.Mouse.Hovered == default)
            menu.Open();

        SyncLeases();
        doomMenuHost.Sync(true);

        var steps = clock.Accumulate(delta);

        for (var i = 0; i < steps; i++)
        {
            menu.Tick();

            if (screenWipe.IsActive)
            {
                screenWipe.Tick(1);
                continue;
            }

            if (!menu.IsOpen && --pageTimer <= 0)
            {
                AdvancePage();
                return;
            }
        }
    }

    /// <inheritdoc />
    public override void Render()
    {
        if (settings.RenderMode == DoomRenderMode.Modern)
        {
            RenderModern();
            return;
        }

        doomMenuHost.Hide();
        frameBuffer.Clear(0);
        var patch = patches.TryGet(activePage) ?? patches.TryGet("TITLEPIC");

        if (patch != null)
            frameBuffer.DrawPatch(patch, Vec2i.Zero);

        if (screenWipe.IsActive)
            screenWipe.CompositeOnto(frameBuffer.Pixels);

        menu.Draw();
        presenter.Present(frameBuffer.Pixels, 0, settings.GammaLevel, AppVulkanPresenter.ClassicDisplayAspect);
    }

    private void RenderModern()
    {
        modern2D.Begin();
        var name = modern2D.TryGetPatchSize(activePage, out _) ? activePage : "TITLEPIC";
        var (origin, scale) = modern2D.ComputeClassicLayout();
        modern2D.DrawFullScreenPatch(name, origin, scale);
        modern2D.Flush(0, settings.GammaLevel, true);

        if (screenWipe.IsActive)
            modernWipe.DrawOverlay(clock.Fraction);
        else modernWipe.CaptureCurrentFrame();

        doomMenuHost.Sync(true);
    }

    private void AdvancePage()
    {
        var count = GetSequenceLength();
        lifecycle.AttractSequence = (lifecycle.AttractSequence + 1) % count;

        if ((lifecycle.AttractSequence & 1) == 1)
        {
            var demoName = $"DEMO{(lifecycle.AttractSequence + 1) / 2}";
            var idx = wadContent.Archive.FindLump(demoName);

            if (idx >= 0)
            {
                lifecycle.StartDemoPlayback(WadDemo.Parse(wadContent.Archive.GetBytes(idx)));
                return;
            }

            lifecycle.AttractSequence = (lifecycle.AttractSequence + 1) % count;
        }

        lifecycle.BeginWipe();
        ApplyCurrentPage();
    }

    private void ApplyCurrentPage()
    {
        var seq = lifecycle.AttractSequence;
        var commercial = wadContent.Identity.Mode == DoomGameMode.Commercial;
        activePage = seq switch
        {
            0 => "TITLEPIC",
            2 => "CREDIT",
            4 => commercial ? "TITLEPIC" : (patches.TryGet("HELP2") != null ? "HELP2" : "CREDIT"),
            _ => "CREDIT",
        };
        pageTimer = seq == 0 || (seq == 4 && commercial)
            ? (commercial ? CommercialTitleTics : TitleDurationTics)
            : PageDurationTics;

        if (seq == 0)
            audio.PlayMusic(commercial ? "D_DM2TTL" : "D_INTRO", false);
    }

    private int GetSequenceLength() =>
        wadContent.Identity.Mode == DoomGameMode.Retail && wadContent.Archive.FindLump("DEMO4") >= 0 ? 8 : 6;

    private void SyncLeases()
    {
        if (!shortcutsLease.IsActive)
            shortcutsLease = controls.MenuShortcutsContext.Acquire();

        var wantScreens = !menu.IsOpen;

        if (wantScreens && !screensLease.IsActive)
            screensLease = controls.ScreensContext.Acquire();
        else if (!wantScreens && screensLease.IsActive)
            screensLease.Dispose();
    }
}

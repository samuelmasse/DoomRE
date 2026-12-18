namespace DoomRE;

/// <summary>Waiting-for-players UDP multiplayer lobby state displayed until the lockstep handshake completes.</summary>
[App]
public class NetLobbyState(
    AppUserSettings settings,
    AppControls controls,
    AppPatchCache patches,
    AppDoomText doomText,
    AppFrameBuffer frameBuffer,
    AppVulkanPresenter presenter,
    AppAudio audio,
    NetLockstepSession net,
    AppWorldLifecycle lifecycle) : State
{
    private InputContextLease launcherLease;

    /// <inheritdoc />
    public override void Load() => launcherLease = controls.LauncherContext.Acquire();

    /// <inheritdoc />
    public override void Unload() => launcherLease.Dispose();

    /// <inheritdoc />
    public override void Update(double delta)
    {
        audio.Update(delta);
        net.Poll();

        if (controls.LauncherBack.WasPressed)
        {
            net.Close();
            lifecycle.ShowDemoScreen();
            return;
        }

        if (net.IsStarted)
            lifecycle.StartNetGame(net.StartInfo, net.LocalPlayerSlot);
    }

    /// <inheritdoc />
    public override void Render()
    {
        frameBuffer.Clear(0);
        var bg = patches.TryGet("TITLEPIC");

        if (bg != null)
            frameBuffer.DrawPatch(bg, Vec2i.Zero);

        frameBuffer.FillRect((24, 68), (272, 64), 0);
        var header = net.IsHost
            ? $"HOSTING {net.PlayerCount}-PLAYER LOCKSTEP GAME"
            : "JOINING LOCKSTEP GAME...";
        var backKey = controls.FormatUpperPrompt(controls.LauncherBack.Id, "ESC");
        doomText.DrawCenteredText(80, header);
        doomText.DrawCenteredText(98, "WAITING FOR ALL PLAYERS");
        doomText.DrawCenteredText(116, $"PRESS {backKey} TO CANCEL");
        presenter.Present(frameBuffer.Pixels, 0, settings.GammaLevel, AppVulkanPresenter.ClassicDisplayAspect);
    }
}

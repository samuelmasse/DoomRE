namespace DoomRE;

/// <summary>Waiting-for-players UDP multiplayer lobby state displayed until the lockstep handshake completes.</summary>
[App]
public class NetLobbyState(
    RootKeyboard keyboard,
    AppUserSettings settings,
    AppPatchCache patches,
    AppDoomText doomText,
    AppFrameBuffer frameBuffer,
    AppVulkanPresenter presenter,
    AppAudio audio,
    NetLockstepSession net,
    AppWorldLifecycle lifecycle) : State
{
    /// <inheritdoc />
    public override void Update(double delta)
    {
        audio.Update(delta);
        net.Poll();

        if (keyboard.IsKeyPressed(Keys.Escape))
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
        doomText.DrawCenteredText(80, header);
        doomText.DrawCenteredText(98, "WAITING FOR ALL PLAYERS");
        doomText.DrawCenteredText(116, "PRESS ESC TO CANCEL");
        presenter.Present(frameBuffer.Pixels, 0, settings.GammaLevel, AppVulkanPresenter.ClassicDisplayAspect);
    }
}

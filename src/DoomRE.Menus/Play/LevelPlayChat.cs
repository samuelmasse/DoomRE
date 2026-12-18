namespace DoomRE;

/// <summary>Handles in-game multiplayer chat composition and incoming chat feed display.</summary>
[Level]
public class LevelPlayChat(
    RootKeyboard keyboard,
    AppAudio audio,
    NetLockstepSession net,
    WorldSession session,
    LevelHudOverlay hudOverlay)
{
    private bool composing;
    private string text = "";

    /// <summary>Gets whether the local player is actively typing a chat message.</summary>
    public bool IsComposing => composing;
    /// <summary>Gets the active chat text buffer when composing, or null otherwise.</summary>
    public string? ActiveText => composing ? text : null;

    /// <summary>Enters chat composition mode.</summary>
    public void BeginCompose()
    {
        composing = true;
        text = "";
    }

    /// <summary>Processes keyboard input while composing a multiplayer chat line.</summary>
    public void HandleInput()
    {
        if (keyboard.IsKeyPressed(Keys.Escape))
        {
            composing = false;
            text = "";
            return;
        }

        if (keyboard.IsKeyPressed(Keys.Enter) || keyboard.IsKeyPressed(Keys.KeypadEnter))
        {
            var trimmed = text.Trim();

            if (trimmed.Length > 0)
            {
                var local = session.State.Totals.ConsolePlayer;
                net.SendChat(trimmed);
                hudOverlay.ShowMessage($"P{local + 1}: {trimmed}");
                audio.PlayGlobalSfx(hudOverlay.ChatSfxName, 64);
            }

            composing = false;
            text = "";
            return;
        }

        if (keyboard.IsKeyPressedRepeated(Keys.Backspace) && text.Length > 0)
            text = text[..^1];

        foreach (var rune in keyboard.Text)
        {
            if (rune.Value is >= 32 and <= 126 && text.Length < NetPacketCodec.MaxChatLength)
                text += char.ToUpperInvariant((char)rune.Value);
        }
    }

    /// <summary>Displays any newly received remote player chat messages on the HUD.</summary>
    public void DrainIncoming()
    {
        while (net.TryDequeueChat(out var chat))
        {
            hudOverlay.ShowMessage($"P{chat.SenderSlot + 1}: {chat.Text}");
            audio.PlayGlobalSfx(hudOverlay.ChatSfxName, 64);
        }
    }
}

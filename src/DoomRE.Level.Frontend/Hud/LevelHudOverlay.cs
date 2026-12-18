namespace DoomRE;

/// <summary>HUD message line, viewport bevel border, automap title, and active PLAYPAL flash (<c>hu_stuff.c</c>).</summary>
[Level]
public class LevelHudOverlay(
    AppWadContent wadContent,
    AppGameCatalog catalog,
    AppUserSettings settings,
    AppPatchCache patches,
    AppDoomText doomText,
    AppFrameBuffer frameBuffer,
    WorldSession session)
{
    private const int MessageDurationTics = 4 * WorldSession.TicRate;

    private string? activeMessage;
    private int messageTimer;

    /// <summary>Gets the classic multiplayer chat notification lump name (<c>DSRADIO</c> or <c>DSTINK</c>).</summary>
    public string ChatSfxName => wadContent.Identity.Mode == DoomGameMode.Commercial ? "DSRADIO" : "DSTINK";
    /// <summary>Gets the active pickup/status message text, or null when none is visible.</summary>
    public string? ActiveMessage => activeMessage;

    /// <summary>Immediately displays <paramref name="message"/> in the top-left HUD message slot.</summary>
    public void ShowMessage(string message)
    {
        activeMessage = message;
        messageTimer = MessageDurationTics;
    }

    /// <summary>Advances the pickup/cheat message timer by one 35 Hz tic.</summary>
    public void Tick(WorldPlayerSession player)
    {
        if (player.Data.Message != null)
        {
            activeMessage = player.Data.Message;
            player.Data.Message = null;
            messageTimer = MessageDurationTics;
        }

        if (messageTimer > 0 && --messageTimer == 0)
            activeMessage = null;
    }

    /// <summary>Draws the classic tiled flat and beveled border whenever <paramref name="screenBlocks"/> is less than 10.</summary>
    public void DrawViewportBorder(int screenBlocks)
    {
        if (screenBlocks >= 10)
            return;

        var viewW = screenBlocks * 32;
        var viewH = (screenBlocks * (AppFrameBuffer.DefaultHeight - LevelStatusBar.BarHeight) / 10) & ~7;
        var vx = (AppFrameBuffer.DefaultWidth - viewW) / 2;
        var vy = (AppFrameBuffer.DefaultHeight - LevelStatusBar.BarHeight - viewH) / 2;

        var flatName = wadContent.Identity.Mode == DoomGameMode.Commercial ? "GRNROCK" : "FLOOR7_2";
        var flat = patches.TryGetFlat(flatName);

        if (flat != null)
            frameBuffer.TileFlat(flat, Vec2i.Zero, (AppFrameBuffer.DefaultWidth, AppFrameBuffer.DefaultHeight - LevelStatusBar.BarHeight));

        for (var x = vx; x < vx + viewW; x += 8)
        {
            DrawPatch("BRDR_T", x, vy - 8);
            DrawPatch("BRDR_B", x, vy + viewH);
        }

        for (var y = vy; y < vy + viewH; y += 8)
        {
            DrawPatch("BRDR_L", vx - 8, y);
            DrawPatch("BRDR_R", vx + viewW, y);
        }

        DrawPatch("BRDR_TL", vx - 8, vy - 8);
        DrawPatch("BRDR_TR", vx + viewW, vy - 8);
        DrawPatch("BRDR_BL", vx - 8, vy + viewH);
        DrawPatch("BRDR_BR", vx + viewW, vy + viewH);
    }

    /// <summary>Draws active top-left HUD message, multiplayer chat prompt, and optional automap level title.</summary>
    public void DrawOverlay(bool automapActive, string? chatInput)
    {
        if (settings.ShowMessages && !string.IsNullOrEmpty(activeMessage))
            doomText.DrawText(0, 0, activeMessage);

        if (chatInput != null)
            doomText.DrawText(0, 10, $"SAY: {chatInput}_");

        if (automapActive)
        {
            var title = catalog.GetMapTitle(wadContent.Identity, session.State.Episode, session.State.Map);
            var y = settings.ScreenBlocks <= 10 ? LevelStatusBar.BarY - 9 : AppFrameBuffer.DefaultHeight - 10;
            doomText.DrawText(0, y, title);
        }
    }

    /// <summary>Computes the active PLAYPAL index (0..13) for damage red, berserk, bonus gold, and radsuit green flashes.</summary>
    public static int ComputePaletteIndex(WorldPlayerSession player)
    {
        var red = player.Data.View.DamageCount;
        var strength = player.Powers[(int)DoomPowerType.Strength];

        if (strength > 0)
        {
            var bzc = 12 - (strength >> 6);

            if (bzc > red)
                red = bzc;
        }

        if (red > 0)
            return Math.Clamp((red + 7) >> 3, 1, 8);

        var bonus = player.Data.View.BonusCount;

        if (bonus > 0)
            return 9 + Math.Clamp((bonus + 7) >> 3, 1, 4) - 1;

        var suit = player.Powers[(int)DoomPowerType.IronFeet];

        if (suit > 4 * 32 || (suit & 8) != 0)
            return 13;

        return 0;
    }

    private void DrawPatch(string name, int x, int y)
    {
        var p = patches.TryGet(name);

        if (p != null)
            frameBuffer.DrawPatch(p, (x, y));
    }
}

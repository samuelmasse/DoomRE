namespace DoomRE;

/// <summary>Native-resolution widescreen status bar, Doomguy face, viewport borders, and HUD messages via <see cref="AppModern2DRenderer"/>.</summary>
[Level]
public class LevelModernHud(
    AppWadContent wadContent,
    AppGameCatalog catalog,
    AppUserSettings settings,
    AppPatchCache patches,
    AppModern2DRenderer modern2D,
    WorldSession session,
    LevelStatusBar statusBar,
    LevelHudOverlay hudOverlay)
{
    private const int GodFaceIndex = 40;
    private const int DeadFaceIndex = 41;

    private readonly string[] faceNames = BuildFaceNames();

    /// <summary>Queues tiled border and bevel patches around a shrunken viewport (<paramref name="screenBlocks"/> &lt; 10).</summary>
    public void DrawViewportBorder(int screenBlocks, Box2 vpRect)
    {
        if (screenBlocks >= 10)
            return;

        var screen = modern2D.ScreenSize;
        var scale = modern2D.ComputeHudScale();
        var availH = screen.Y * ((200f - LevelStatusBar.BarHeight) / 200f);
        var flatName = wadContent.Identity.Mode == DoomGameMode.Commercial ? "GRNROCK" : "FLOOR7_2";

        DrawBorderFlatQuad(flatName, (0f, 0f), (screen.X, vpRect.Min.Y), scale);
        DrawBorderFlatQuad(flatName, (0f, vpRect.Max.Y), (screen.X, MathF.Max(0f, availH - vpRect.Max.Y)), scale);
        DrawBorderFlatQuad(flatName, (0f, vpRect.Min.Y), (vpRect.Min.X, vpRect.Size.Y), scale);
        DrawBorderFlatQuad(flatName, (vpRect.Max.X, vpRect.Min.Y), (MathF.Max(0f, screen.X - vpRect.Max.X), vpRect.Size.Y), scale);

        var bw = 8f * scale.X;
        var bh = 8f * scale.Y;

        for (var x = vpRect.Min.X; x < vpRect.Max.X; x += bw)
        {
            modern2D.DrawPatch("BRDR_T", Vec2.Zero, (x, vpRect.Min.Y - bh), scale);
            modern2D.DrawPatch("BRDR_B", Vec2.Zero, (x, vpRect.Max.Y), scale);
        }

        for (var y = vpRect.Min.Y; y < vpRect.Max.Y; y += bh)
        {
            modern2D.DrawPatch("BRDR_L", Vec2.Zero, (vpRect.Min.X - bw, y), scale);
            modern2D.DrawPatch("BRDR_R", Vec2.Zero, (vpRect.Max.X, y), scale);
        }

        modern2D.DrawPatch("BRDR_TL", Vec2.Zero, (vpRect.Min.X - bw, vpRect.Min.Y - bh), scale);
        modern2D.DrawPatch("BRDR_TR", Vec2.Zero, (vpRect.Max.X, vpRect.Min.Y - bh), scale);
        modern2D.DrawPatch("BRDR_BL", Vec2.Zero, (vpRect.Min.X - bw, vpRect.Max.Y), scale);
        modern2D.DrawPatch("BRDR_BR", Vec2.Zero, (vpRect.Max.X, vpRect.Max.Y), scale);
    }

    /// <summary>Queues the crisp native-resolution DOOM status bar (using widescreen STBAR when available, else tiled flat wings).</summary>
    public void DrawStatusBar(WorldPlayerSession player)
    {
        var screen = modern2D.ScreenSize;
        var scale = modern2D.ComputeHudScale();
        var barH = LevelStatusBar.BarHeight * scale.Y;
        var barY = screen.Y - barH;
        var stWidth = modern2D.TryGetPatchSize("STBAR", out var stSize) ? stSize.X : AppFrameBuffer.DefaultWidth;
        var stbarPxW = stWidth * scale.X;
        var stbarLeft = (screen.X - stbarPxW) * 0.5f;

        if (stbarLeft > 0.5f)
        {
            var flatName = wadContent.Identity.Mode == DoomGameMode.Commercial ? "GRNROCK" : "FLOOR7_2";
            modern2D.DrawTiledFlat(flatName, (0f, barY), (stbarLeft + 1f, barH), scale);
            modern2D.DrawTiledFlat(flatName, (stbarLeft + stbarPxW - 1f, barY), (screen.X - (stbarLeft + stbarPxW) + 1f, barH), scale);
        }

        var origin = new Vec2((screen.X - AppFrameBuffer.DefaultWidth * scale.X) * 0.5f, 0f);
        var barOffsetX = (AppFrameBuffer.DefaultWidth - stWidth) * 0.5f;
        modern2D.DrawPatch("STBAR", (barOffsetX, LevelStatusBar.BarY), origin, scale);

        if (session.State.Rules.Deathmatch != 0)
            DrawTallNumber(138f, 171f, SumFrags(player), 2, false, origin, scale);
        else DrawArmsGrid(player, origin, scale);

        if (session.State.Rules.IsNetGame)
            modern2D.DrawPatch($"STFB{session.State.Totals.DisplayPlayer}", (143f, 169f), origin, scale);

        var ammoType = DoomInfoCatalog.GetWeapon(player.Data.Combat.ReadyWeapon).Ammo;

        if (ammoType != DoomAmmoType.NoAmmo)
            DrawTallNumber(44f, 171f, player.Ammo[(int)ammoType], 3, false, origin, scale);

        DrawTallNumber(90f, 171f, player.Data.Combat.Health, 3, true, origin, scale);
        DrawTallNumber(221f, 171f, player.Data.Combat.ArmorPoints, 3, true, origin, scale);
        DrawKeys(player, origin, scale);
        DrawAmmoTallies(player, origin, scale);

        var faceIdx = Math.Clamp(statusBar.ActiveFaceIndex, 0, DeadFaceIndex);
        modern2D.DrawPatch(faceNames[faceIdx], (143f, 168f), origin, scale);
    }

    /// <summary>Queues top-left HUD pickup/status messages, multiplayer chat prompt, and automap title.</summary>
    public void DrawOverlay(bool automapActive, string? chatInput)
    {
        var scale = modern2D.ComputeHudScale();
        var margin = new Vec2(4f * scale.X, 4f * scale.Y);

        if (settings.ShowMessages && !string.IsNullOrEmpty(hudOverlay.ActiveMessage))
            modern2D.DrawText(Vec2.Zero, hudOverlay.ActiveMessage, margin, scale);

        if (chatInput != null)
            modern2D.DrawText((0f, 10f), $"SAY: {chatInput}_", margin, scale);

        if (automapActive)
        {
            var title = catalog.GetMapTitle(wadContent.Identity, session.State.Episode, session.State.Map);
            var y = settings.ScreenBlocks <= 10 ? LevelStatusBar.BarY - 11f : AppFrameBuffer.DefaultHeight - 12f;
            modern2D.DrawText((0f, y), title, (margin.X, 0f), scale);
        }
    }

    private void DrawBorderFlatQuad(string flatName, Vec2 pos, Vec2 size, Vec2 scale)
    {
        if (size.X > 0.5f && size.Y > 0.5f)
            modern2D.DrawTiledFlat(flatName, pos, size, scale);
    }

    private void DrawArmsGrid(WorldPlayerSession player, Vec2 origin, Vec2 scale)
    {
        modern2D.DrawPatch("STARMS", (104f, LevelStatusBar.BarY), origin, scale);

        for (var i = 0; i < 6; i++)
        {
            var owned = player.WeaponsOwned[i + 1];
            var prefix = owned ? "STYSNUM" : "STGNUM";
            var x = 111f + (i % 3) * 12f;
            var y = 172f + (i / 3) * 10f;
            modern2D.DrawPatch($"{prefix}{i + 2}", (x, y), origin, scale);
        }
    }

    private void DrawKeys(WorldPlayerSession player, Vec2 origin, Vec2 scale)
    {
        DrawKeySlot(player, DoomCard.BlueCard, DoomCard.BlueSkull, 171f, origin, scale);
        DrawKeySlot(player, DoomCard.YellowCard, DoomCard.YellowSkull, 181f, origin, scale);
        DrawKeySlot(player, DoomCard.RedCard, DoomCard.RedSkull, 191f, origin, scale);
    }

    private void DrawKeySlot(WorldPlayerSession player, DoomCard card, DoomCard skull, float y, Vec2 origin, Vec2 scale)
    {
        if (player.Cards[(int)skull])
            modern2D.DrawPatch($"STKEYS{(int)skull}", (239f, y), origin, scale);
        else if (player.Cards[(int)card])
            modern2D.DrawPatch($"STKEYS{(int)card}", (239f, y), origin, scale);
    }

    private void DrawAmmoTallies(WorldPlayerSession player, Vec2 origin, Vec2 scale)
    {
        ReadOnlySpan<float> rows = [173f, 179f, 191f, 185f];

        for (var i = 0; i < 4; i++)
        {
            DrawSmallNumber(288f, rows[i], player.Ammo[i], 3, origin, scale);
            DrawSmallNumber(314f, rows[i], player.MaxAmmo[i], 3, origin, scale);
        }
    }

    private void DrawTallNumber(float rightX, float y, int value, int maxDigits, bool percent, Vec2 origin, Vec2 scale)
    {
        var zero = patches.TryGet("STTNUM0");

        if (zero == null)
            return;

        if (percent)
            modern2D.DrawPatch("STTPRCNT", (rightX, y), origin, scale);

        var neg = value < 0;
        var num = Math.Abs(value);
        var x = rightX;
        var w = (float)zero.Width;
        var digits = maxDigits;

        if (num == 0)
        {
            modern2D.DrawPatch("STTNUM0", (x - w, y), origin, scale);
            return;
        }

        while (num > 0 && digits-- > 0)
        {
            x -= w;
            modern2D.DrawPatch($"STTNUM{num % 10}", (x, y), origin, scale);
            num /= 10;
        }

        if (neg)
            modern2D.DrawPatch("STTMINUS", (x - 8f, y), origin, scale);
    }

    private void DrawSmallNumber(float rightX, float y, int value, int maxDigits, Vec2 origin, Vec2 scale)
    {
        var zero = patches.TryGet("STYSNUM0");

        if (zero == null)
            return;

        var num = Math.Max(0, value);
        var x = rightX;
        var w = (float)zero.Width;

        if (num == 0)
        {
            modern2D.DrawPatch("STYSNUM0", (x - w, y), origin, scale);
            return;
        }

        while (num > 0 && maxDigits-- > 0)
        {
            x -= w;
            modern2D.DrawPatch($"STYSNUM{num % 10}", (x, y), origin, scale);
            num /= 10;
        }
    }

    private static int SumFrags(WorldPlayerSession player)
    {
        var sum = 0;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
            sum += player.Frags[i];

        return sum;
    }

    private static string[] BuildFaceNames()
    {
        var names = new string[DeadFaceIndex + 1];

        for (var g = 0; g < 5; g++)
        {
            var b = g * 8;
            names[b] = $"STFST{g}0";
            names[b + 1] = $"STFST{g}1";
            names[b + 2] = $"STFST{g}2";
            names[b + 3] = $"STFTR{g}0";
            names[b + 4] = $"STFTL{g}0";
            names[b + 5] = $"STFOUCH{g}";
            names[b + 6] = $"STFEVL{g}";
            names[b + 7] = $"STFKILL{g}";
        }

        names[GodFaceIndex] = "STFGOD0";
        names[DeadFaceIndex] = "STFDEAD0";
        return names;
    }
}

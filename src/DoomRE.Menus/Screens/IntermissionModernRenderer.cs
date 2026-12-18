namespace DoomRE;

/// <summary>Native-resolution GPU renderer for DOOM intermission maps, animated <c>WIA*</c> overlays, tallies, and scoreboards.</summary>
[World]
public class IntermissionModernRenderer(
    AppWadContent wadContent,
    AppUserSettings settings,
    AppPatchCache patches,
    AppModern2DRenderer modern2D,
    WorldSession session,
    WorldIntermissionRunner runner,
    IntermissionBackdrop backdrop)
{
    private const int MaxTimeDisplaySeconds = 61 * 59;
    private const int SpacingY = 33;
    private const int NgStatsY = 50;
    private const int NgSpacingX = 64;
    private const int DmMatrixX = 42;
    private const int DmMatrixY = 68;
    private const int DmSpacingX = 40;
    private const int DmTotalsX = 269;

    private static readonly Vec2i[][] EpisodeNodes =
    [
        [(185, 164), (148, 143), (69, 122), (209, 102), (116, 89), (166, 55), (71, 56), (135, 29), (71, 24)],
        [(254, 25), (97, 50), (188, 64), (128, 78), (214, 92), (133, 130), (208, 136), (148, 140), (235, 158)],
        [(156, 168), (48, 154), (174, 95), (265, 75), (130, 48), (279, 23), (198, 48), (140, 25), (281, 136)],
    ];

    /// <summary>Renders the current intermission stage at full native swapchain resolution.</summary>
    public void Draw()
    {
        modern2D.Begin();
        var (origin, scale) = modern2D.ComputeClassicLayout();
        backdrop.DrawBackgroundModern(origin, scale);

        if (runner.Stage == WorldIntermissionStage.StatCount)
            DrawStats(origin, scale);
        else DrawShowNextLocation(origin, scale);

        modern2D.Flush(0, settings.GammaLevel, true);
    }

    private void DrawStats(Vec2 origin, Vec2 scale)
    {
        var summary = session.Intermission.Summary;
        DrawLevelPatch(summary.LastMapIndex, 2f, origin, scale);
        modern2D.DrawPatch("WIF", (108f, 22f), origin, scale);

        if (session.State.Rules.IsNetGame)
        {
            if (session.State.Rules.Deathmatch != 0)
                DrawDeathmatchStats(origin, scale);
            else DrawNetgameStats(origin, scale);

            return;
        }

        modern2D.DrawPatch("WIOSTK", (50f, 50f), origin, scale);
        DrawPercent(270f, 50f, runner.DisplayKills, origin, scale);
        modern2D.DrawPatch("WIOSTI", (50f, 82f), origin, scale);
        DrawPercent(270f, 82f, runner.DisplayItems, origin, scale);
        modern2D.DrawPatch("WISCRT2", (50f, 114f), origin, scale);
        DrawPercent(270f, 114f, runner.DisplaySecrets, origin, scale);
        modern2D.DrawPatch("WITIME", (16f, 168f), origin, scale);
        DrawTime(144f, 168f, runner.DisplayTimeSeconds, origin, scale);

        if (summary.EpisodeIndex < 3 || wadContent.Identity.Mode == DoomGameMode.Commercial)
        {
            modern2D.DrawPatch("WIPAR", (176f, 168f), origin, scale);
            DrawTime(304f, 168f, runner.DisplayParSeconds, origin, scale);
        }
    }

    private void DrawShowNextLocation(Vec2 origin, Vec2 scale)
    {
        var summary = session.Intermission.Summary;

        if (wadContent.Identity.Mode != DoomGameMode.Commercial && summary.EpisodeIndex < 3)
        {
            var nodes = EpisodeNodes[summary.EpisodeIndex];
            var last = summary.LastMapIndex == 8 ? summary.NextMapIndex - 1 : summary.LastMapIndex;

            for (var i = 0; i <= last && i < nodes.Length; i++)
                modern2D.DrawPatch("WISPLAT", (nodes[i].X, nodes[i].Y), origin, scale);

            if (summary.DidSecret && nodes.Length > 8)
                modern2D.DrawPatch("WISPLAT", (nodes[8].X, nodes[8].Y), origin, scale);

            if ((runner.ShowNextPointer || runner.Stage == WorldIntermissionStage.NoState)
                && summary.NextMapIndex >= 0 && summary.NextMapIndex < nodes.Length)
            {
                var pt = nodes[summary.NextMapIndex];
                modern2D.DrawPatch(pt.X < 250 ? "WIURH0" : "WIURH1", (pt.X, pt.Y), origin, scale);
            }
        }

        if (summary.NextMapIndex >= 0)
        {
            modern2D.DrawPatch("WIENTER", (98f, 2f), origin, scale);
            DrawLevelPatch(summary.NextMapIndex, 22f, origin, scale);
        }
    }

    private void DrawNetgameStats(Vec2 origin, Vec2 scale)
    {
        var doFrags = AnyPlayerHasFrags();
        var star = patches.TryGet("STFST01");
        var percent = patches.TryGet("WIPCNT");
        var killsTitle = patches.TryGet("WIOSTK");
        var pWidth = percent != null ? percent.Width : 12;
        var ngX = 32 + (star != null ? star.Width : 24) / 2 + (doFrags ? 0 : 32);

        DrawRightAligned("WIOSTK", ngX + NgSpacingX, NgStatsY, origin, scale);
        DrawRightAligned("WIOSTI", ngX + 2 * NgSpacingX, NgStatsY, origin, scale);
        DrawRightAligned("WIOSTS", ngX + 3 * NgSpacingX, NgStatsY, origin, scale);

        if (doFrags)
            DrawRightAligned("WIFRGS", ngX + 4 * NgSpacingX, NgStatsY, origin, scale);

        var y = NgStatsY + (killsTitle != null ? killsTitle.Height : 14);
        var summary = session.Intermission.Summary;
        var me = session.State.Totals.ConsolePlayer;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            var info = session.Intermission.Players[i];

            if (!info.InGame)
                continue;

            var badge = patches.TryGet($"STPB{i}");
            var badgeW = badge != null ? badge.Width : 24;
            modern2D.DrawPatch($"STPB{i}", (ngX - badgeW, y), origin, scale);

            if (i == me)
                modern2D.DrawPatch("STFST01", (ngX - badgeW, y), origin, scale);

            DrawPercent(ngX + NgSpacingX - pWidth, y + 10, runner.DisplayKills < 0 ? -1 : (info.Kills * 100) / summary.MaxKills, origin, scale);
            DrawPercent(ngX + 2 * NgSpacingX - pWidth, y + 10, runner.DisplayItems < 0 ? -1 : (info.Items * 100) / summary.MaxItems, origin, scale);
            DrawPercent(ngX + 3 * NgSpacingX - pWidth, y + 10, runner.DisplaySecrets < 0 ? -1 : (info.Secrets * 100) / summary.MaxSecrets, origin, scale);

            if (doFrags && runner.DisplaySecrets >= 0)
                DrawNumber(ngX + 4 * NgSpacingX, y + 10, ComputeFragSum(i), origin, scale);

            y += SpacingY;
        }
    }

    private void DrawDeathmatchStats(Vec2 origin, Vec2 scale)
    {
        var total = patches.TryGet("WIMSTT");

        if (total != null)
            modern2D.DrawPatch("WIMSTT", (DmTotalsX - total.Width * 0.5f, DmMatrixY - SpacingY + 10), origin, scale);

        modern2D.DrawPatch("WIKILRS", (10f, 100f), origin, scale);
        modern2D.DrawPatch("WIVCTMS", (5f, 50f), origin, scale);

        var me = session.State.Totals.ConsolePlayer;
        var zero = patches.TryGet("WINUM0");
        var digitW = zero != null ? zero.Width : 12;
        var y = DmMatrixY;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            var x = DmMatrixX + DmSpacingX;

            if (session.Intermission.Players[i].InGame)
            {
                var badge = patches.TryGet($"STPB{i}");
                var halfW = badge != null ? badge.Width * 0.5f : 12f;
                modern2D.DrawPatch($"STPB{i}", (DmMatrixX + (i + 1) * DmSpacingX - halfW, DmMatrixY - SpacingY), origin, scale);
                modern2D.DrawPatch($"STPB{i}", (DmMatrixX - halfW, y), origin, scale);

                if (i == me)
                {
                    modern2D.DrawPatch("STFDEAD0", (DmMatrixX + (i + 1) * DmSpacingX - halfW, DmMatrixY - SpacingY), origin, scale);
                    modern2D.DrawPatch("STFST01", (DmMatrixX - halfW, y), origin, scale);
                }

                for (var j = 0; j < WorldSession.MaxPlayers; j++)
                {
                    if (session.Intermission.Players[j].InGame)
                        DrawNumber(x + digitW, y + 10, Math.Clamp(session.Players[i].Frags[j], -99, 99), origin, scale);

                    x += DmSpacingX;
                }

                DrawNumber(DmTotalsX + digitW, y + 10, Math.Clamp(ComputeFragSum(i), -99, 99), origin, scale);
            }

            y += SpacingY;
        }
    }

    private void DrawLevelPatch(int mapIndex, float y, Vec2 origin, Vec2 scale)
    {
        var summary = session.Intermission.Summary;
        var name = wadContent.Identity.Mode == DoomGameMode.Commercial
            ? $"CWILV{mapIndex:00}"
            : $"WILV{summary.EpisodeIndex}{mapIndex}";
        var patch = patches.TryGet(name);

        if (patch != null)
            modern2D.DrawPatch(name, ((AppFrameBuffer.DefaultWidth - patch.Width) * 0.5f, y), origin, scale);
        else
        {
            var fallback = wadContent.Identity.Mode == DoomGameMode.Commercial
                ? $"MAP{mapIndex + 1:00}"
                : $"E{summary.EpisodeIndex + 1}M{mapIndex + 1}";
            modern2D.DrawCenteredText(y, fallback, origin, scale);
        }
    }

    private void DrawPercent(float rightX, float y, int value, Vec2 origin, Vec2 scale)
    {
        if (value < 0)
            return;

        modern2D.DrawPatch("WIPCNT", (rightX, y), origin, scale);
        DrawNumber(rightX, y, value, origin, scale);
    }

    private void DrawTime(float rightX, float y, int seconds, Vec2 origin, Vec2 scale)
    {
        if (seconds < 0)
            return;

        if (seconds > MaxTimeDisplaySeconds)
        {
            var sucks = patches.TryGet("WISUCKS");

            if (sucks != null)
                modern2D.DrawPatch("WISUCKS", (rightX - sucks.Width, y), origin, scale);

            return;
        }

        var mins = seconds / 60;
        var secs = seconds % 60;
        DrawNumber(rightX, y, secs, origin, scale);

        if (secs < 10)
            modern2D.DrawPatch("WINUM0", (rightX - 24f, y), origin, scale);

        modern2D.DrawPatch("WICOLON", (rightX - 36f, y), origin, scale);
        DrawNumber(rightX - 36f, y, mins, origin, scale);
    }

    private void DrawNumber(float rightX, float y, int value, Vec2 origin, Vec2 scale)
    {
        var zero = patches.TryGet("WINUM0");

        if (zero == null)
            return;

        var w = (float)zero.Width;
        var x = rightX;
        var neg = value < 0;
        var n = neg ? -value : value;

        if (n == 0)
        {
            modern2D.DrawPatch("WINUM0", (x - w, y), origin, scale);
            return;
        }

        while (n > 0)
        {
            x -= w;
            modern2D.DrawPatch($"WINUM{n % 10}", (x, y), origin, scale);
            n /= 10;
        }

        if (neg)
            modern2D.DrawPatch("WIMINUS", (x - 8f, y), origin, scale);
    }

    private void DrawRightAligned(string name, float rightX, float y, Vec2 origin, Vec2 scale)
    {
        var p = patches.TryGet(name);

        if (p != null)
            modern2D.DrawPatch(name, (rightX - p.Width, y), origin, scale);
    }

    private bool AnyPlayerHasFrags()
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.Intermission.Players[i].InGame && ComputeFragSum(i) != 0)
                return true;
        }

        return false;
    }

    private int ComputeFragSum(int playerIdx)
    {
        var total = 0;
        var frags = session.Players[playerIdx].Frags;

        for (var j = 0; j < WorldSession.MaxPlayers; j++)
        {
            if (session.Intermission.Players[j].InGame && j != playerIdx)
                total += frags[j];
        }

        return total - frags[playerIdx];
    }
}

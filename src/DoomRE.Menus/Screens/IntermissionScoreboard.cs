namespace DoomRE;

/// <summary>Draws 4-player cooperative and Deathmatch intermission scoreboards (<c>wi_stuff.c</c>).</summary>
[World]
public class IntermissionScoreboard(
    AppPatchCache patches,
    AppFrameBuffer frameBuffer,
    WorldSession session,
    IntermissionBackdrop backdrop)
{
    private const int SpacingY = 33;
    private const int NgStatsY = 50;
    private const int NgSpacingX = 64;
    private const int DmMatrixX = 42;
    private const int DmMatrixY = 68;
    private const int DmSpacingX = 40;
    private const int DmTotalsX = 269;

    /// <summary>Draws the 4-player cooperative intermission tally table (<c>WI_drawNetgameStats</c>).</summary>
    public void DrawNetgameStats(WorldIntermissionRunner runner)
    {
        var doFrags = AnyPlayerHasFrags();
        var star = patches.TryGet("STFST01");
        var percent = patches.TryGet("WIPCNT");
        var killsTitle = patches.TryGet("WIOSTK");
        var pWidth = percent != null ? percent.Width : 12;
        var ngX = 32 + (star != null ? star.Width : 24) / 2 + (doFrags ? 0 : 32);

        DrawRightAligned("WIOSTK", ngX + NgSpacingX, NgStatsY);
        DrawRightAligned("WIOSTI", ngX + 2 * NgSpacingX, NgStatsY);
        DrawRightAligned("WIOSTS", ngX + 3 * NgSpacingX, NgStatsY);

        if (doFrags)
            DrawRightAligned("WIFRGS", ngX + 4 * NgSpacingX, NgStatsY);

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

            if (badge != null)
                frameBuffer.DrawPatch(badge, (ngX - badgeW, y));

            if (i == me && star != null)
                frameBuffer.DrawPatch(star, (ngX - badgeW, y));

            var kPct = runner.DisplayKills < 0 ? -1 : (info.Kills * 100) / summary.MaxKills;
            var iPct = runner.DisplayItems < 0 ? -1 : (info.Items * 100) / summary.MaxItems;
            var sPct = runner.DisplaySecrets < 0 ? -1 : (info.Secrets * 100) / summary.MaxSecrets;
            backdrop.DrawPercent(ngX + NgSpacingX - pWidth, y + 10, kPct);
            backdrop.DrawPercent(ngX + 2 * NgSpacingX - pWidth, y + 10, iPct);
            backdrop.DrawPercent(ngX + 3 * NgSpacingX - pWidth, y + 10, sPct);

            if (doFrags && runner.DisplaySecrets >= 0)
                backdrop.DrawNumber(ngX + 4 * NgSpacingX, y + 10, ComputeFragSum(i));

            y += SpacingY;
        }
    }

    /// <summary>Draws the 4x4 Deathmatch killers/victims frag matrix and totals (<c>WI_drawDeathmatchStats</c>).</summary>
    public void DrawDeathmatchStats()
    {
        DrawDeathmatchHeaders();
        DrawDeathmatchMatrix();
    }

    private void DrawDeathmatchHeaders()
    {
        var total = patches.TryGet("WIMSTT");

        if (total != null)
            frameBuffer.DrawPatch(total, (DmTotalsX - total.Width / 2, DmMatrixY - SpacingY + 10));

        DrawPatch("WIKILRS", 10, 100);
        DrawPatch("WIVCTMS", 5, 50);

        var me = session.State.Totals.ConsolePlayer;
        var x = DmMatrixX + DmSpacingX;
        var y = DmMatrixY;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (session.Intermission.Players[i].InGame)
            {
                var badge = patches.TryGet($"STPB{i}");
                var halfW = badge != null ? badge.Width / 2 : 12;

                if (badge != null)
                {
                    frameBuffer.DrawPatch(badge, (x - halfW, DmMatrixY - SpacingY));
                    frameBuffer.DrawPatch(badge, (DmMatrixX - halfW, y));
                }

                if (i == me)
                {
                    DrawPatch("STFDEAD0", x - halfW, DmMatrixY - SpacingY);
                    DrawPatch("STFST01", DmMatrixX - halfW, y);
                }
            }

            x += DmSpacingX;
            y += SpacingY;
        }
    }

    private void DrawDeathmatchMatrix()
    {
        var zero = patches.TryGet("WINUM0");
        var digitW = zero != null ? zero.Width : 12;
        var y = DmMatrixY + 10;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            var x = DmMatrixX + DmSpacingX;

            if (session.Intermission.Players[i].InGame)
            {
                for (var j = 0; j < WorldSession.MaxPlayers; j++)
                {
                    if (session.Intermission.Players[j].InGame)
                        backdrop.DrawNumber(x + digitW, y, Math.Clamp(session.Players[i].Frags[j], -99, 99));

                    x += DmSpacingX;
                }

                backdrop.DrawNumber(DmTotalsX + digitW, y, Math.Clamp(ComputeFragSum(i), -99, 99));
            }

            y += SpacingY;
        }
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

    private void DrawRightAligned(string name, int rightX, int y)
    {
        var p = patches.TryGet(name);

        if (p != null)
            frameBuffer.DrawPatch(p, (rightX - p.Width, y));
    }

    private void DrawPatch(string name, int x, int y)
    {
        var p = patches.TryGet(name);

        if (p != null)
            frameBuffer.DrawPatch(p, (x, y));
    }
}

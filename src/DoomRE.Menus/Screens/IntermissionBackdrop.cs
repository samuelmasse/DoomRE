namespace DoomRE;

/// <summary>DOOM 1 animated intermission overlays (<c>WIA*</c>) and tally numeric/time formatters (<c>wi_stuff.c</c>).</summary>
[World]
public class IntermissionBackdrop(
    AppWadContent wadContent,
    AppPatchCache patches,
    AppFrameBuffer frameBuffer,
    AppModern2DRenderer modern2D,
    WorldSession session,
    WorldRandom random)
{
    private const int MaxTimeDisplaySeconds = 61 * 59;

    private static readonly AnimDef[][] EpisodeAnims =
    [
        [
            new(false, 11, 3, 224, 104, 0), new(false, 11, 3, 184, 160, 0), new(false, 11, 3, 112, 136, 0),
            new(false, 11, 3, 72, 112, 0), new(false, 11, 3, 88, 96, 0), new(false, 11, 3, 64, 48, 0),
            new(false, 11, 3, 192, 40, 0), new(false, 11, 3, 136, 16, 0), new(false, 11, 3, 80, 16, 0),
            new(false, 11, 3, 64, 24, 0),
        ],
        [
            new(true, 11, 1, 128, 136, 1), new(true, 11, 1, 128, 136, 2), new(true, 11, 1, 128, 136, 3),
            new(true, 11, 1, 128, 136, 4), new(true, 11, 1, 128, 136, 5), new(true, 11, 1, 128, 136, 6),
            new(true, 11, 1, 128, 136, 7), new(true, 11, 3, 192, 144, 8), new(true, 11, 1, 128, 136, 8),
        ],
        [
            new(false, 11, 3, 104, 168, 0), new(false, 11, 3, 40, 136, 0), new(false, 11, 3, 160, 96, 0),
            new(false, 11, 3, 104, 80, 0), new(false, 11, 3, 120, 32, 0), new(false, 8, 3, 40, 0, 0),
        ],
    ];

    private readonly AnimRuntime[] runtime = new AnimRuntime[10];

    /// <summary>Initializes animated background patch timers for the active episode (<c>WI_initAnimatedBack</c>).</summary>
    public void InitAnimations(int bcnt)
    {
        var ep = session.Intermission.Summary.EpisodeIndex;

        if (wadContent.Identity.Mode == DoomGameMode.Commercial || ep < 0 || ep >= EpisodeAnims.Length)
            return;

        var defs = EpisodeAnims[ep];

        for (var i = 0; i < defs.Length; i++)
        {
            var nextTic = defs[i].IsLevel
                ? bcnt + 1
                : bcnt + 1 + (random.MRandom() % defs[i].Period);
            runtime[i] = new() { Counter = -1, NextTic = nextTic };
        }
    }

    /// <summary>Advances DOOM 1 episode backdrop animations by one 35 Hz tick (<c>WI_updateAnimatedBack</c>).</summary>
    public void UpdateAnimations(int bcnt, WorldIntermissionStage stage)
    {
        var summary = session.Intermission.Summary;
        var ep = summary.EpisodeIndex;

        if (wadContent.Identity.Mode == DoomGameMode.Commercial || ep < 0 || ep >= EpisodeAnims.Length)
            return;

        var defs = EpisodeAnims[ep];

        for (var i = 0; i < defs.Length; i++)
        {
            ref var rt = ref runtime[i];

            if (bcnt != rt.NextTic)
                continue;

            var def = defs[i];

            if (!def.IsLevel)
            {
                if (++rt.Counter >= def.Frames)
                    rt.Counter = 0;

                rt.NextTic = bcnt + def.Period;
            }
            else if (!(stage == WorldIntermissionStage.StatCount && i == 7) && summary.NextMapIndex == def.Level)
            {
                rt.Counter++;

                if (rt.Counter >= def.Frames)
                    rt.Counter = def.Frames - 1;

                rt.NextTic = bcnt + def.Period;
            }
        }
    }

    /// <summary>Draws the intermission backdrop graphic and any active DOOM 1 <c>WIA*</c> map animations.</summary>
    public void DrawBackground()
    {
        var ep = session.Intermission.Summary.EpisodeIndex;
        var isClassicMap = wadContent.Identity.Mode != DoomGameMode.Commercial && ep >= 0 && ep < EpisodeAnims.Length;
        DrawPatch(isClassicMap ? $"WIMAP{ep}" : "INTERPIC", 0, 0);

        if (!isClassicMap)
            return;

        var defs = EpisodeAnims[ep];

        for (var i = 0; i < defs.Length; i++)
        {
            var frame = runtime[i].Counter;

            if (frame < 0)
                continue;

            var animIdx = ep == 1 && i == 8 ? 4 : i;
            DrawPatch($"WIA{ep}{animIdx:00}{frame:00}", defs[i].X, defs[i].Y);
        }
    }

    /// <summary>Draws the intermission backdrop graphic and DOOM 1 <c>WIA*</c> animations via <see cref="AppModern2DRenderer"/>.</summary>
    public void DrawBackgroundModern(Vec2 origin, Vec2 scale)
    {
        var ep = session.Intermission.Summary.EpisodeIndex;
        var isClassicMap = wadContent.Identity.Mode != DoomGameMode.Commercial && ep >= 0 && ep < EpisodeAnims.Length;
        modern2D.DrawFullScreenPatch(isClassicMap ? $"WIMAP{ep}" : "INTERPIC", origin, scale);

        if (!isClassicMap)
            return;

        var defs = EpisodeAnims[ep];

        for (var i = 0; i < defs.Length; i++)
        {
            var frame = runtime[i].Counter;

            if (frame < 0)
                continue;

            var animIdx = ep == 1 && i == 8 ? 4 : i;
            modern2D.DrawPatch($"WIA{ep}{animIdx:00}{frame:00}", (defs[i].X, defs[i].Y), origin, scale);
        }
    }

    /// <summary>Draws a right-aligned percentage with <c>WIPCNT</c>.</summary>
    public void DrawPercent(int rightX, int y, int value)
    {
        if (value < 0)
            return;

        DrawPatch("WIPCNT", rightX, y);
        DrawNumber(rightX, y, value);
    }

    /// <summary>Draws a MM:SS timer or <c>WISUCKS</c> when exceeding 1 hour.</summary>
    public void DrawTime(int rightX, int y, int seconds)
    {
        if (seconds < 0)
            return;

        if (seconds > MaxTimeDisplaySeconds)
        {
            var sucks = patches.TryGet("WISUCKS");

            if (sucks != null)
                frameBuffer.DrawPatch(sucks, (rightX - sucks.Width, y));

            return;
        }

        var mins = seconds / 60;
        var secs = seconds % 60;
        DrawNumber(rightX, y, secs);

        if (secs < 10)
            DrawPatch("WINUM0", rightX - 24, y);

        DrawPatch("WICOLON", rightX - 36, y);
        DrawNumber(rightX - 36, y, mins);
    }

    /// <summary>Draws a right-aligned signed integer using <c>WINUM0..9</c> and <c>WIMINUS</c>.</summary>
    public void DrawNumber(int rightX, int y, int value)
    {
        var zero = patches.TryGet("WINUM0");

        if (zero == null)
            return;

        var w = zero.Width;
        var x = rightX;
        var neg = value < 0;
        var n = neg ? -value : value;

        if (n == 0)
        {
            frameBuffer.DrawPatch(zero, (x - w, y));
            return;
        }

        while (n > 0)
        {
            x -= w;
            DrawPatch($"WINUM{n % 10}", x, y);
            n /= 10;
        }

        if (neg)
            DrawPatch("WIMINUS", x - 8, y);
    }

    private void DrawPatch(string name, int x, int y)
    {
        var p = patches.TryGet(name);

        if (p != null)
            frameBuffer.DrawPatch(p, (x, y));
    }

    private readonly record struct AnimDef(bool IsLevel, int Period, int Frames, int X, int Y, int Level);

    private struct AnimRuntime
    {
        public int Counter;
        public int NextTic;
    }
}

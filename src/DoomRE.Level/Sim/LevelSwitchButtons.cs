namespace DoomRE;

/// <summary>Switch texture toggle table and active repeatable button timers (<c>p_switch.c</c>).</summary>
[Level]
public class LevelSwitchButtons(
    AppWadContent wadContent,
    LevelMap map,
    LevelEvents events)
{
    private const int ButtonTime = 35;

    private static readonly (string Off, string On)[] SwitchPairs =
    [
        ("SW1BRCOM", "SW2BRCOM"), ("SW1BRN1", "SW2BRN1"), ("SW1BRN2", "SW2BRN2"), ("SW1BRNGN", "SW2BRNGN"),
        ("SW1BROWN", "SW2BROWN"), ("SW1COMM", "SW2COMM"), ("SW1COMP", "SW2COMP"), ("SW1DIRT", "SW2DIRT"),
        ("SW1EXIT", "SW2EXIT"), ("SW1GRAY", "SW2GRAY"), ("SW1GRAY1", "SW2GRAY1"), ("SW1METAL", "SW2METAL"),
        ("SW1PIPE", "SW2PIPE"), ("SW1SLAD", "SW2SLAD"), ("SW1STARG", "SW2STARG"), ("SW1STON1", "SW2STON1"),
        ("SW1STON2", "SW2STON2"), ("SW1STONE", "SW2STONE"), ("SW1STRTN", "SW2STRTN"),
        ("SW1BLUE", "SW2BLUE"), ("SW1CMT", "SW2CMT"), ("SW1GARG", "SW2GARG"), ("SW1GSTON", "SW2GSTON"),
        ("SW1HOT", "SW2HOT"), ("SW1LION", "SW2LION"), ("SW1SATYR", "SW2SATYR"), ("SW1SKIN", "SW2SKIN"),
        ("SW1VINE", "SW2VINE"), ("SW1WOOD", "SW2WOOD"),
        ("SW1PANEL", "SW2PANEL"), ("SW1ROCK", "SW2ROCK"), ("SW1MET2", "SW2MET2"), ("SW1WDMET", "SW2WDMET"),
        ("SW1BRIK", "SW2BRIK"), ("SW1MOD1", "SW2MOD1"), ("SW1ZIM", "SW2ZIM"), ("SW1STON6", "SW2STON6"),
        ("SW1TEK", "SW2TEK"), ("SW1MARB", "SW2MARB"), ("SW1SKULL", "SW2SKULL"),
    ];

    private readonly Dictionary<int, int> switchOpposite = [];
    private readonly List<ActiveButton> buttons = [];

    /// <summary>Builds the off/on switch texture lookup table from the active WAD texture catalog.</summary>
    public void Initialize()
    {
        var tex = wadContent.Textures;

        foreach (var (off, on) in SwitchPairs)
        {
            var a = tex.FindTexture(off);
            var b = tex.FindTexture(on);

            if (a > 0 && b > 0)
            {
                switchOpposite[a] = b;
                switchOpposite[b] = a;
            }
        }
    }

    /// <summary>Counts down repeatable switch buttons and restores their textures after 1 second.</summary>
    public void TickButtons()
    {
        for (var i = buttons.Count - 1; i >= 0; i--)
        {
            var btn = buttons[i];

            if (--btn.Timer <= 0)
            {
                RestoreButtonTexture(btn);
                events.EmitSectorSound(btn.SectorIndex, btn.SoundPos, DoomSfxId.sfx_swtchn);
                buttons.RemoveAt(i);
            }
            else buttons[i] = btn;
        }
    }

    /// <summary>Toggles a linedef's switch texture and starts a restore timer when <paramref name="useAgain"/> is true.</summary>
    public void ChangeSwitchTexture(int lineIdx, bool useAgain, bool isExit)
    {
        ref readonly var line = ref map.Linedefs[lineIdx];

        if (line.Sides.RightSidedef < 0)
            return;

        ref var side = ref map.Sidedefs[line.Sides.RightSidedef];
        var sec = map.Sectors[line.Sides.FrontSector];
        var pos = (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y);
        var sfx = isExit ? DoomSfxId.sfx_swtchx : DoomSfxId.sfx_swtchn;

        if (switchOpposite.TryGetValue(side.TopTexture, out var topOpp))
        {
            var prev = side.TopTexture;
            side.TopTexture = topOpp;
            RecordSwitchActivation(lineIdx, 0, prev, sec.Index, pos, sfx, useAgain);
        }
        else if (switchOpposite.TryGetValue(side.MidTexture, out var midOpp))
        {
            var prev = side.MidTexture;
            side.MidTexture = midOpp;
            RecordSwitchActivation(lineIdx, 1, prev, sec.Index, pos, sfx, useAgain);
        }
        else if (switchOpposite.TryGetValue(side.BottomTexture, out var botOpp))
        {
            var prev = side.BottomTexture;
            side.BottomTexture = botOpp;
            RecordSwitchActivation(lineIdx, 2, prev, sec.Index, pos, sfx, useAgain);
        }
    }

    /// <summary>Serializes active repeatable switch button timers to <paramref name="w"/>.</summary>
    public void WriteButtons(BinaryWriter w)
    {
        w.Write(buttons.Count);

        foreach (var btn in buttons)
        {
            w.Write(btn.LineIndex);
            w.Write(btn.Where);
            w.Write(btn.OriginalTexture);
            w.Write(btn.Timer);
            w.Write(btn.SectorIndex);
            w.Write(btn.SoundPos.X);
            w.Write(btn.SoundPos.Y);
        }
    }

    /// <summary>Restores active repeatable switch button timers from <paramref name="r"/>.</summary>
    public void ReadButtons(BinaryReader r)
    {
        buttons.Clear();
        var count = r.ReadInt32();

        for (var i = 0; i < count; i++)
        {
            var lineIndex = r.ReadInt32();
            var where = r.ReadInt32();
            var origTex = r.ReadInt32();
            var timer = r.ReadInt32();
            var secIndex = r.ReadInt32();
            var pos = new Vec2i(r.ReadInt32(), r.ReadInt32());
            buttons.Add(new(lineIndex, where, origTex, timer, secIndex, pos));
        }
    }

    private void RecordSwitchActivation(
        int lineIdx,
        int where,
        int prevTexture,
        int sectorIndex,
        Vec2i pos,
        DoomSfxId sfx,
        bool useAgain)
    {
        events.EmitSectorSound(sectorIndex, pos, sfx);

        if (useAgain)
            buttons.Add(new(lineIdx, where, prevTexture, ButtonTime, sectorIndex, pos));
    }

    private void RestoreButtonTexture(ActiveButton btn)
    {
        ref var side = ref map.Sidedefs[map.Linedefs[btn.LineIndex].Sides.RightSidedef];

        if (btn.Where == 0)
            side.TopTexture = btn.OriginalTexture;
        else if (btn.Where == 1)
            side.MidTexture = btn.OriginalTexture;
        else side.BottomTexture = btn.OriginalTexture;
    }

    private record struct ActiveButton(
        int LineIndex,
        int Where,
        int OriginalTexture,
        int Timer,
        int SectorIndex,
        Vec2i SoundPos);
}

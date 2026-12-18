namespace DoomRE;

/// <summary>Authentic DOOM vector automap with follow, grid, zoom, marks, and IDDT cheat modes (<c>am_map.c</c>).</summary>
[Level]
public class LevelAutomap(
    AppUserSettings settings,
    AppPatchCache patches,
    AppFrameBuffer frameBuffer,
    WorldSession session,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelMobjBag mobjs)
{
    private const byte WallColor = 176;
    private const byte FloorChangeColor = 64;
    private const byte CeilingChangeColor = 231;
    private const byte UnseenColor = 96;
    private const byte GridColor = 104;
    private const byte PlayerColor = 209;
    private const byte ThingColor = 112;
    private const float MinScale = 0.015f;
    private const float MaxScale = 0.35f;

    private readonly List<Vec2i> marks = [];
    private AutomapState state = new() { Follow = true, Scale = 0.06f };

    /// <summary>Gets whether the vector automap view is currently displayed.</summary>
    public bool IsActive => state.Active;
    /// <summary>Gets whether the automap tracks the player's movement automatically.</summary>
    public bool IsFollow => state.Follow;
    /// <summary>Gets whether the automap overlay grid is enabled.</summary>
    public bool IsGrid => state.Grid;
    /// <summary>Gets the current automap zoom scale.</summary>
    public float Scale => state.Scale;
    /// <summary>Gets the current automap center in map units.</summary>
    public Vec2i Center => state.Center;
    /// <summary>Gets the number of user-placed automap marks.</summary>
    public int MarkCount => marks.Count;
    /// <summary>Gets all user-placed automap marks in map units.</summary>
    public ReadOnlySpan<Vec2i> Marks => CollectionsMarshal.AsSpan(marks);
    /// <summary>Gets or sets the IDDT reveal cheat level (0 = normal, 1 = all lines, 2 = all lines + things).</summary>
    public int CheatLevel
    {
        get => state.CheatLevel;
        set => state.CheatLevel = Math.Clamp(value, 0, 2);
    }

    /// <summary>Explicitly shows or hides the automap, recentering on <paramref name="player"/> when opened.</summary>
    public void SetActive(bool active, WorldPlayerSession player)
    {
        state.Active = active;

        if (state.Active && thinkers.TryGet(player.Data.MobjSlot, out var mo))
            state.Center = (mo.Position.X >> Fixed16.FracBits, mo.Position.Y >> Fixed16.FracBits);
    }

    /// <summary>Handles automap-specific toggle, zoom, grid, follow, pan, and mark keys.</summary>
    public void HandleInput(RootKeyboard keyboard, WorldPlayerSession player)
    {
        if (keyboard.IsKeyPressed(Keys.Tab))
            Toggle(player);

        if (!state.Active)
            return;

        if (keyboard.IsKeyPressed(Keys.F))
        {
            state.Follow = !state.Follow;
            player.Data.Message = state.Follow ? "Follow Mode ON" : "Follow Mode OFF";
        }

        if (keyboard.IsKeyPressed(Keys.G))
        {
            state.Grid = !state.Grid;
            player.Data.Message = state.Grid ? "Grid ON" : "Grid OFF";
        }

        if (keyboard.IsKeyPressed(Keys.M))
            AddMark(player);

        if (keyboard.IsKeyPressed(Keys.C))
        {
            marks.Clear();
            player.Data.Message = "All Marks Cleared";
        }

        if (keyboard.IsKeyPressed(Keys.D0))
            state.Scale = state.Scale > 0.04f ? 0.025f : 0.06f;

        if (keyboard.IsKeyDown(Keys.Equal) || keyboard.IsKeyDown(Keys.KeypadAdd))
            state.Scale = Math.Min(MaxScale, state.Scale * 1.04f);

        if (keyboard.IsKeyDown(Keys.Minus) || keyboard.IsKeyDown(Keys.KeypadSubtract))
            state.Scale = Math.Max(MinScale, state.Scale * 0.96f);

        if (!state.Follow)
            PanWithKeys(keyboard);
    }

    /// <summary>Draws the full-viewport vector automap onto <see cref="AppFrameBuffer"/>.</summary>
    public void Draw(WorldPlayerSession player)
    {
        if (!state.Active)
            return;

        var viewH = settings.ScreenBlocks <= 10
            ? AppFrameBuffer.DefaultHeight - LevelStatusBar.BarHeight
            : AppFrameBuffer.DefaultHeight;

        frameBuffer.FillRect(Vec2i.Zero, (AppFrameBuffer.DefaultWidth, viewH), 0);

        if (state.Follow && thinkers.TryGet(player.Data.MobjSlot, out var mo))
            state.Center = (mo.Position.X >> Fixed16.FracBits, mo.Position.Y >> Fixed16.FracBits);

        var halfW = AppFrameBuffer.DefaultWidth / 2;
        var halfH = viewH / 2;

        if (state.Grid)
            DrawGrid(halfW, halfH, viewH);

        DrawWalls(player, halfW, halfH, viewH);

        if (state.CheatLevel >= 2)
            DrawThings(halfW, halfH, viewH);

        DrawMarks(halfW, halfH, viewH);
        DrawPlayers(halfW, halfH, viewH);
    }

    private void Toggle(WorldPlayerSession player)
    {
        state.Active = !state.Active;

        if (state.Active && thinkers.TryGet(player.Data.MobjSlot, out var mo))
            state.Center = (mo.Position.X >> Fixed16.FracBits, mo.Position.Y >> Fixed16.FracBits);
    }

    private void AddMark(WorldPlayerSession player)
    {
        if (marks.Count >= 10)
            marks.RemoveAt(0);

        marks.Add(state.Center);
        player.Data.Message = $"Marked Spot {marks.Count - 1}";
    }

    private void PanWithKeys(RootKeyboard keyboard)
    {
        var step = Math.Max(4, (int)(4.0f / state.Scale));
        var cx = state.Center.X;
        var cy = state.Center.Y;

        if (keyboard.IsKeyDown(Keys.Up))
            cy += step;

        if (keyboard.IsKeyDown(Keys.Down))
            cy -= step;

        if (keyboard.IsKeyDown(Keys.Right))
            cx += step;

        if (keyboard.IsKeyDown(Keys.Left))
            cx -= step;

        state.Center = (cx, cy);
    }

    private void DrawGrid(int halfW, int halfH, int viewH)
    {
        var spanX = (int)(halfW / state.Scale) + 128;
        var spanY = (int)(halfH / state.Scale) + 128;
        var minX = ((state.Center.X - spanX) / 128) * 128;
        var maxX = state.Center.X + spanX;
        var minY = ((state.Center.Y - spanY) / 128) * 128;
        var maxY = state.Center.Y + spanY;

        for (var x = minX; x <= maxX; x += 128)
        {
            var sx = WorldToScreenX(x, halfW);
            frameBuffer.DrawLine((sx, 0), (sx, viewH - 1), GridColor, viewH);
        }

        for (var y = minY; y <= maxY; y += 128)
        {
            var sy = WorldToScreenY(y, halfH);
            frameBuffer.DrawLine((0, sy), (AppFrameBuffer.DefaultWidth - 1, sy), GridColor, viewH);
        }
    }

    private void DrawWalls(WorldPlayerSession player, int halfW, int halfH, int viewH)
    {
        var allMap = player.Powers[(int)DoomPowerType.AllMap] > 0;

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref readonly var line = ref map.Linedefs[i];
            var mapped = (line.Flags & DoomLineFlags.Mapped) != 0;
            var dontDraw = (line.Flags & DoomLineFlags.DontDraw) != 0;

            if (state.CheatLevel == 0 && (dontDraw || (!mapped && !allMap)))
                continue;

            var color = PickLineColor(in line, mapped);
            var v1 = map.Vertexes[line.Geo.V1];
            var v2 = map.Vertexes[line.Geo.V2];
            var p0 = WorldToScreen((v1.X >> Fixed16.FracBits, v1.Y >> Fixed16.FracBits), halfW, halfH);
            var p1 = WorldToScreen((v2.X >> Fixed16.FracBits, v2.Y >> Fixed16.FracBits), halfW, halfH);
            frameBuffer.DrawLine(p0, p1, color, viewH);
        }
    }

    private byte PickLineColor(in LevelLinedef line, bool mapped)
    {
        if (!mapped && state.CheatLevel == 0)
            return UnseenColor;

        if (line.Sides.BackSector < 0 || (line.Flags & DoomLineFlags.Secret) != 0)
            return WallColor;

        var front = map.Sectors[line.Sides.FrontSector].Metrics;
        var back = map.Sectors[line.Sides.BackSector].Metrics;

        if (front.FloorHeight != back.FloorHeight)
            return FloorChangeColor;

        if (front.CeilingHeight != back.CeilingHeight)
            return CeilingChangeColor;

        return state.CheatLevel > 0 ? UnseenColor : FloorChangeColor;
    }

    private void DrawThings(int halfW, int halfH, int viewH)
    {
        foreach (var mo in mobjs.Ents)
        {
            if (mo.PlayerIndex >= 0)
                continue;

            var p = WorldToScreen((mo.Position.X >> Fixed16.FracBits, mo.Position.Y >> Fixed16.FracBits), halfW, halfH);
            frameBuffer.DrawLine((p.X - 2, p.Y + 2), (p.X + 2, p.Y + 2), ThingColor, viewH);
            frameBuffer.DrawLine((p.X - 2, p.Y + 2), (p.X, p.Y - 2), ThingColor, viewH);
            frameBuffer.DrawLine((p.X + 2, p.Y + 2), (p.X, p.Y - 2), ThingColor, viewH);
        }
    }

    private void DrawMarks(int halfW, int halfH, int viewH)
    {
        for (var i = 0; i < marks.Count; i++)
        {
            var p = WorldToScreen(marks[i], halfW, halfH);

            if ((uint)p.X >= AppFrameBuffer.DefaultWidth || (uint)p.Y >= (uint)viewH)
                continue;

            var glyph = patches.TryGet($"AMMNUM{i}");

            if (glyph != null)
                frameBuffer.DrawPatch(glyph, p);
        }
    }

    private void DrawPlayers(int halfW, int halfH, int viewH)
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!session.PlayersInGame[i] || !thinkers.TryGet(session.Players[i].Data.MobjSlot, out var mo))
                continue;

            var c = WorldToScreen((mo.Position.X >> Fixed16.FracBits, mo.Position.Y >> Fixed16.FracBits), halfW, halfH);
            var cos = DoomTables.Cos(mo.Angle) / (float)Fixed16.FracUnit;
            var sin = DoomTables.Sin(mo.Angle) / (float)Fixed16.FracUnit;
            var tip = new Vec2i(c.X + (int)(cos * 6f), c.Y - (int)(sin * 6f));
            var tail = new Vec2i(c.X - (int)(cos * 5f), c.Y + (int)(sin * 5f));
            var left = new Vec2i(c.X + (int)((cos - sin) * 2.5f), c.Y - (int)((sin + cos) * 2.5f));
            var right = new Vec2i(c.X + (int)((cos + sin) * 2.5f), c.Y - (int)((sin - cos) * 2.5f));
            frameBuffer.DrawLine(tail, tip, PlayerColor, viewH);
            frameBuffer.DrawLine(tip, left, PlayerColor, viewH);
            frameBuffer.DrawLine(tip, right, PlayerColor, viewH);
        }
    }

    private Vec2i WorldToScreen(Vec2i world, int halfW, int halfH) =>
        (WorldToScreenX(world.X, halfW), WorldToScreenY(world.Y, halfH));

    private int WorldToScreenX(int wx, int halfW) => halfW + (int)((wx - state.Center.X) * state.Scale);
    private int WorldToScreenY(int wy, int halfH) => halfH - (int)((wy - state.Center.Y) * state.Scale);

    private struct AutomapState
    {
        public bool Active;
        public bool Follow;
        public bool Grid;
        public float Scale;
        public Vec2i Center;
        public int CheatLevel;
    }
}

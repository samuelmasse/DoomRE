namespace DoomRE;

/// <summary>Native-resolution widescreen GPU vector automap sharing live state with <see cref="LevelAutomap"/>.</summary>
[Level]
public class LevelModernAutomap(
    AppUserSettings settings,
    AppModern2DRenderer modern2D,
    WorldSession session,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelMobjBag mobjs,
    LevelAutomap automap,
    LevelRenderSnapshot snapshot)
{
    private const byte WallColor = 176;
    private const byte FloorChangeColor = 64;
    private const byte CeilingChangeColor = 231;
    private const byte UnseenColor = 96;
    private const byte GridColor = 104;
    private const byte PlayerColor = 209;
    private const byte ThingColor = 112;

    /// <summary>Queues crisp full-resolution vector automap lines and markers into <see cref="AppModern2DRenderer"/>.</summary>
    public void Draw(WorldPlayerSession player, float interpAlpha)
    {
        if (!automap.IsActive)
            return;

        var screen = modern2D.ScreenSize;
        var hudScale = modern2D.ComputeHudScale();
        var viewH = settings.ScreenBlocks <= 10
            ? screen.Y - LevelStatusBar.BarHeight * hudScale.Y
            : screen.Y;

        modern2D.DrawSolidRect(Vec2.Zero, (screen.X, viewH), 0, 0);

        var centerWorld = new Vec2(automap.Center.X, automap.Center.Y);

        if (automap.IsFollow && thinkers.TryGet(player.Data.MobjSlot, out var mo))
        {
            var (pos, _) = snapshot.LerpMobj(mo, interpAlpha);
            centerWorld = (pos.X, pos.Y);
        }

        var mapScale = automap.Scale * hudScale.Y;
        var half = new Vec2(screen.X * 0.5f, viewH * 0.5f);

        if (automap.IsGrid)
            DrawGrid(centerWorld, half, viewH, screen.X, mapScale);

        DrawWalls(player, centerWorld, half, mapScale);

        if (automap.CheatLevel >= 2)
            DrawThings(centerWorld, half, mapScale, interpAlpha);

        DrawMarks(centerWorld, half, viewH, screen.X, mapScale, hudScale);
        DrawPlayers(centerWorld, half, mapScale, hudScale.Y, interpAlpha);
    }

    private void DrawGrid(Vec2 center, Vec2 half, float viewH, float viewW, float mapScale)
    {
        var spanX = half.X / mapScale + 128f;
        var spanY = half.Y / mapScale + 128f;
        var minX = MathF.Floor((center.X - spanX) / 128f) * 128f;
        var maxX = center.X + spanX;
        var minY = MathF.Floor((center.Y - spanY) / 128f) * 128f;
        var maxY = center.Y + spanY;

        for (var x = minX; x <= maxX; x += 128f)
        {
            var sx = half.X + (x - center.X) * mapScale;
            modern2D.DrawLine((sx, 0f), (sx, viewH), GridColor);
        }

        for (var y = minY; y <= maxY; y += 128f)
        {
            var sy = half.Y - (y - center.Y) * mapScale;
            modern2D.DrawLine((0f, sy), (viewW, sy), GridColor);
        }
    }

    private void DrawWalls(WorldPlayerSession player, Vec2 center, Vec2 half, float mapScale)
    {
        var allMap = player.Powers[(int)DoomPowerType.AllMap] > 0;

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref readonly var line = ref map.Linedefs[i];
            var mapped = (line.Flags & DoomLineFlags.Mapped) != 0;
            var dontDraw = (line.Flags & DoomLineFlags.DontDraw) != 0;

            if (automap.CheatLevel == 0 && (dontDraw || (!mapped && !allMap)))
                continue;

            var color = PickLineColor(in line, mapped);
            var v1 = map.Vertexes[line.Geo.V1];
            var v2 = map.Vertexes[line.Geo.V2];
            var p0 = WorldToScreen((v1.X / (float)Fixed16.FracUnit, v1.Y / (float)Fixed16.FracUnit), center, half, mapScale);
            var p1 = WorldToScreen((v2.X / (float)Fixed16.FracUnit, v2.Y / (float)Fixed16.FracUnit), center, half, mapScale);
            modern2D.DrawLine(p0, p1, color);
        }
    }

    private byte PickLineColor(in LevelLinedef line, bool mapped)
    {
        if (!mapped && automap.CheatLevel == 0)
            return UnseenColor;

        if (line.Sides.BackSector < 0 || (line.Flags & DoomLineFlags.Secret) != 0)
            return WallColor;

        var front = map.Sectors[line.Sides.FrontSector].Metrics;
        var back = map.Sectors[line.Sides.BackSector].Metrics;

        if (front.FloorHeight != back.FloorHeight)
            return FloorChangeColor;

        if (front.CeilingHeight != back.CeilingHeight)
            return CeilingChangeColor;

        return automap.CheatLevel > 0 ? UnseenColor : FloorChangeColor;
    }

    private void DrawThings(Vec2 center, Vec2 half, float mapScale, float alpha)
    {
        var r = MathF.Max(3f, 8f * mapScale);

        foreach (var mo in mobjs.Ents)
        {
            if (mo.PlayerIndex >= 0)
                continue;

            var (pos, _) = snapshot.LerpMobj(mo, alpha);
            var p = WorldToScreen((pos.X, pos.Y), center, half, mapScale);
            modern2D.DrawLine((p.X - r, p.Y + r), (p.X + r, p.Y + r), ThingColor);
            modern2D.DrawLine((p.X - r, p.Y + r), (p.X, p.Y - r), ThingColor);
            modern2D.DrawLine((p.X + r, p.Y + r), (p.X, p.Y - r), ThingColor);
        }
    }

    private void DrawMarks(Vec2 center, Vec2 half, float viewH, float viewW, float mapScale, Vec2 hudScale)
    {
        var marks = automap.Marks;

        for (var i = 0; i < marks.Length; i++)
        {
            var p = WorldToScreen((marks[i].X, marks[i].Y), center, half, mapScale);

            if (p.X < 0f || p.X >= viewW || p.Y < 0f || p.Y >= viewH)
                continue;

            modern2D.DrawPatch($"AMMNUM{i}", Vec2.Zero, p, hudScale);
        }
    }

    private void DrawPlayers(Vec2 center, Vec2 half, float mapScale, float uiScale, float alpha)
    {
        var arrowLen = 6f * uiScale;
        var tailLen = 5f * uiScale;
        var wingLen = 2.5f * uiScale;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!session.PlayersInGame[i] || !thinkers.TryGet(session.Players[i].Data.MobjSlot, out var mo))
                continue;

            var (pos, ang) = snapshot.LerpMobj(mo, alpha);
            var c = WorldToScreen((pos.X, pos.Y), center, half, mapScale);
            var rad = ang * (float)(2.0 * Math.PI / 4294967296.0);
            var cos = MathF.Cos(rad);
            var sin = MathF.Sin(rad);
            var tip = new Vec2(c.X + cos * arrowLen, c.Y - sin * arrowLen);
            var tail = new Vec2(c.X - cos * tailLen, c.Y + sin * tailLen);
            var left = new Vec2(c.X + (cos - sin) * wingLen, c.Y - (sin + cos) * wingLen);
            var right = new Vec2(c.X + (cos + sin) * wingLen, c.Y - (sin - cos) * wingLen);
            modern2D.DrawLine(tail, tip, PlayerColor);
            modern2D.DrawLine(tip, left, PlayerColor);
            modern2D.DrawLine(tip, right, PlayerColor);
        }
    }

    private static Vec2 WorldToScreen(Vec2 world, Vec2 center, Vec2 half, float mapScale) =>
        (half.X + (world.X - center.X) * mapScale, half.Y - (world.Y - center.Y) * mapScale);
}

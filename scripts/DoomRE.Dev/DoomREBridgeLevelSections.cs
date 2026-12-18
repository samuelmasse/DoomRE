namespace DoomRE;

/// <summary>Builds <see cref="LevelScope"/> inspection sections for map geometry, monster roster, and active/special sectors.</summary>
public class DoomREBridgeLevelSections(DoomREBridgeLookup lookup)
{
    /// <summary>Inspects one <see cref="LevelScope"/> section (<c>level</c>, <c>monsters</c>, or <c>sectors</c>).</summary>
    public bool TryInspect(LevelScope level, long scopeId, string name, out BridgeSectionData data)
    {
        if (name.Equals("level", StringComparison.OrdinalIgnoreCase))
        {
            data = new(scopeId, "level", "Level", "kv", BuildLevelPayload(level));
            return true;
        }

        if (name.Equals("monsters", StringComparison.OrdinalIgnoreCase))
        {
            data = new(scopeId, "monsters", "Monsters", "mixed", BuildMonstersPayload(level));
            return true;
        }

        if (name.Equals("sectors", StringComparison.OrdinalIgnoreCase))
        {
            data = new(scopeId, "sectors", "Sectors", "mixed", BuildSectorsPayload(level));
            return true;
        }

        data = null!;
        return false;
    }

    private Dictionary<string, object?> BuildLevelPayload(LevelScope level)
    {
        var instances = level.SnapshotInstances();
        var hasDescriptor = lookup.TryFindValue<LevelDescriptor>(instances, out var descriptor);
        var map = lookup.FindService<LevelMap>(instances);
        var sim = lookup.FindService<LevelSimulation>(instances);
        var arena = lookup.FindService<LevelEntArena>(instances);
        var mobjs = lookup.FindService<LevelMobjBag>(instances);
        var thinkers = lookup.FindService<LevelSectorThinkerBag>(instances);
        var bsp = lookup.FindService<LevelBspRenderer>(instances);
        var segs = lookup.FindService<BspSegPass>(instances);
        var planes = lookup.FindService<BspPlanePass>(instances);
        var sprites = lookup.FindService<BspSpritePass>(instances);
        var automap = lookup.FindService<LevelAutomap>(instances);
        var hasPlayer = lookup.TryGetConsolePlayer(level, out _, out _, out var playerMo);

        return new()
        {
            ["MapLump"] = hasDescriptor ? descriptor.MapLumpName : "n/a",
            ["LevelTimeTics"] = sim?.LevelTime ?? 0,
            ["LevelTimeSeconds"] = sim != null ? Math.Round(sim.LevelTime / (double)WorldSession.TicRate, 2) : 0.0,
            ["SimMs"] = sim != null ? Math.Round(sim.LastTickMs, 3) : 0.0,
            ["RenderMs"] = bsp != null ? Math.Round(bsp.LastRenderMs, 3) : 0.0,
            ["PlayerPos"] = hasPlayer ? lookup.FormatFixedPos(playerMo.Position) : "n/a",
            ["PlayerAngleDeg"] = hasPlayer ? Math.Round(playerMo.Angle * DoomREBridgeLookup.BamToDegrees, 1) : 0.0,
            ["PlayerSector"] = hasPlayer ? playerMo.Sector : -1,
            ["Vertexes"] = map?.Vertexes.Length ?? 0,
            ["Linedefs"] = map?.Linedefs.Length ?? 0,
            ["Sidedefs"] = map?.Sidedefs.Length ?? 0,
            ["Sectors"] = map?.Sectors.Length ?? 0,
            ["Segs"] = map?.Segs.Length ?? 0,
            ["Subsectors"] = map?.Subsectors.Length ?? 0,
            ["BspNodes"] = map?.Nodes.Length ?? 0,
            ["BlockmapGrid"] = map != null ? $"{map.Blockmap.GridSize.X}x{map.Blockmap.GridSize.Y}" : "n/a",
            ["LiveEnts"] = arena?.Allocated ?? 0,
            ["Mobjs"] = mobjs?.Count ?? 0,
            ["SectorThinkers"] = thinkers?.Count ?? 0,
            ["LastSubsectors"] = bsp?.LastSubsectorCount ?? 0,
            ["LastDrawSegs"] = segs?.DrawSegs.Count ?? 0,
            ["LastVisplanes"] = planes?.ActivePlaneCount ?? 0,
            ["LastVisSprites"] = sprites?.VisibleSpriteCount ?? 0,
            ["AutomapActive"] = automap?.IsActive ?? false,
            ["AutomapCheat"] = automap?.CheatLevel ?? 0,
        };
    }

    private object BuildMonstersPayload(LevelScope level)
    {
        var mobjs = lookup.FindService<LevelMobjBag>(level);
        var world = lookup.FindAncestorScope<WorldScope>(level);
        var session = world != null ? lookup.FindService<WorldSession>(world) : null;

        if (mobjs == null)
            return new { summary = new Dictionary<string, object?> { ["Status"] = "Unavailable" }, tables = (object[])[] };

        var counts = CollectMonsterCounts(mobjs, out var totalAlive, out var totalDead);
        List<object[]> rows = [];

        foreach (var (type, entry) in counts)
            rows.Add([lookup.FormatMobjName(type, default), type.ToString(), entry.Alive, entry.Dead, entry.TotalHp]);

        rows.Sort(static (a, b) =>
        {
            var byAlive = ((int)b[2]).CompareTo((int)a[2]);
            return byAlive != 0 ? byAlive : StringComparer.OrdinalIgnoreCase.Compare((string)a[0], (string)b[0]);
        });

        var summary = new Dictionary<string, object?>
        {
            ["AliveMonsters"] = totalAlive,
            ["DeadMonsters"] = totalDead,
            ["MapTotalKills"] = session?.State.Totals.TotalKills ?? 0,
            ["DistinctTypes"] = counts.Count,
        };
        var columns = new[] { "Monster", "MobjType", "Alive", "Dead", "RemainingHP" };
        return new { summary, tables = new object[] { new { title = "Monster Roster", columns, rows } } };
    }

    private static Dictionary<DoomMobjType, (int Alive, int Dead, int TotalHp)> CollectMonsterCounts(
        LevelMobjBag mobjs,
        out int totalAlive,
        out int totalDead)
    {
        var counts = new Dictionary<DoomMobjType, (int Alive, int Dead, int TotalHp)>();
        totalAlive = 0;
        totalDead = 0;

        foreach (var mo in mobjs.Ents)
        {
            if ((mo.Flags & DoomMobjFlags.CountKill) == 0 && mo.MobjType != DoomMobjType.MT_SKULL)
                continue;

            counts.TryGetValue(mo.MobjType, out var cur);

            if (mo.Health > 0 && (mo.Flags & DoomMobjFlags.Corpse) == 0)
            {
                cur.Alive++;
                cur.TotalHp += mo.Health;
                totalAlive++;
            }
            else
            {
                cur.Dead++;
                totalDead++;
            }

            counts[mo.MobjType] = cur;
        }

        return counts;
    }

    private object BuildSectorsPayload(LevelScope level)
    {
        var map = lookup.FindService<LevelMap>(level);
        var thinkers = lookup.FindService<LevelSectorThinkerBag>(level);

        if (map == null)
            return new { summary = new Dictionary<string, object?> { ["Status"] = "Unavailable" }, tables = (object[])[] };

        var activeRows = CollectActiveSectorRows(thinkers);
        var specialRows = CollectSpecialSectorRows(map, out var secretCount);
        var summary = new Dictionary<string, object?>
        {
            ["TotalSectors"] = map.Sectors.Length,
            ["ActiveThinkers"] = activeRows.Count,
            ["SpecialOrTagged"] = specialRows.Count,
            ["RemainingSecrets"] = secretCount,
        };
        return new
        {
            summary,
            tables = new object[]
            {
                new
                {
                    title = "Active Sector Thinkers",
                    columns = new[] { "Sector", "Kind", "Dir", "Speed", "TargetZ", "Counter" },
                    rows = activeRows,
                },
                new
                {
                    title = "Special & Tagged Sectors",
                    columns = new[] { "Sector", "Tag", "Special", "FloorZ", "CeilZ", "Light", "Things" },
                    rows = specialRows,
                },
            },
        };
    }

    private static List<object[]> CollectActiveSectorRows(LevelSectorThinkerBag? thinkers)
    {
        List<object[]> rows = [];

        if (thinkers == null)
            return rows;

        foreach (var ent in thinkers.Ents)
        {
            var d = ent.SectorThinker;
            var dir = d.Direction > 0 ? "Up" : d.Direction < 0 ? "Down" : "Wait";
            rows.Add([
                d.SectorIndex,
                d.Kind.ToString(),
                dir,
                Math.Round(d.Speed * DoomREBridgeLookup.InvFracUnit, 2),
                Math.Round(d.TargetHeight * DoomREBridgeLookup.InvFracUnit, 1),
                d.Counter,
            ]);
        }

        return rows;
    }

    private static List<object[]> CollectSpecialSectorRows(LevelMap map, out int secretCount)
    {
        List<object[]> rows = [];
        secretCount = 0;

        for (var i = 0; i < map.Sectors.Length; i++)
        {
            var sec = map.Sectors[i];
            var m = sec.Metrics;

            if (m.Special == 9)
                secretCount++;

            if (m.Special == 0 && m.Tag == 0)
                continue;

            rows.Add([
                i,
                m.Tag,
                m.Special,
                m.FloorHeight >> Fixed16.FracBits,
                m.CeilingHeight >> Fixed16.FracBits,
                m.LightLevel,
                sec.ThingSlots.Count,
            ]);
        }

        return rows;
    }
}

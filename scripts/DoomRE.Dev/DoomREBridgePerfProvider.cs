namespace DoomRE;

/// <summary>Exposes DOOM simulation, software BSP renderer, Ent, and audio metrics inside <c>GET /api/perf</c>.</summary>
public class DoomREBridgePerfProvider(DoomREBridgeLookup lookup) : IBridgePerfProvider
{
    /// <inheritdoc />
    public void CollectExtra(Dictionary<string, object?> extra)
    {
        var app = lookup.FindActiveScope<AppScope>();

        if (app != null)
            CollectAppMetrics(app, extra);

        var world = lookup.FindActiveScope<WorldScope>();

        if (world != null)
            CollectWorldMetrics(world, extra);

        var level = lookup.FindActiveScope<LevelScope>();

        if (level != null)
            CollectLevelMetrics(level, extra);
    }

    private void CollectAppMetrics(AppScope app, Dictionary<string, object?> extra)
    {
        var instances = app.SnapshotInstances();
        var settings = lookup.FindService<AppUserSettings>(instances);
        var audio = lookup.FindService<AppAudio>(instances);
        var presenter = lookup.FindService<AppVulkanPresenter>(instances);

        if (settings != null)
        {
            extra["screenBlocks"] = settings.ScreenBlocks;
            extra["gamma"] = settings.GammaLevel;
        }

        if (presenter != null)
            extra["fbSize"] = $"{presenter.FramebufferSize.X}x{presenter.FramebufferSize.Y}";

        if (audio != null)
        {
            extra["activeSfx"] = audio.CountActiveSfxChannels();
            extra["cachedSfx"] = audio.CachedSfxCount;
            extra["music"] = audio.ActiveMusicLump ?? "none";
        }
    }

    private void CollectWorldMetrics(WorldScope world, Dictionary<string, object?> extra)
    {
        var instances = world.SnapshotInstances();
        var session = lookup.FindService<WorldSession>(instances);
        var random = lookup.FindService<WorldRandom>(instances);
        var simClock = lookup.FindService<WorldSimulationClock>(instances);
        var demo = lookup.FindService<WorldDemoRunner>(instances);

        if (session != null)
        {
            extra["gameState"] = session.State.GameState.ToString();
            extra["gameTic"] = session.State.Totals.GameTic;
            extra["skill"] = session.State.Rules.Skill.ToString();
        }

        if (random != null)
            extra["rngIndex"] = random.SimulationIndex;

        if (simClock != null)
            extra["timeScale"] = simClock.IsPaused ? 0f : MathF.Round(simClock.Speed, 3);

        if (demo != null && demo.IsPlaying && demo.ActiveDemo != null)
            extra["demoTic"] = $"{demo.TicCursor}/{demo.ActiveDemo.Tics.Length}";
    }

    private void CollectLevelMetrics(LevelScope level, Dictionary<string, object?> extra)
    {
        var instances = level.SnapshotInstances();

        if (lookup.TryFindValue<LevelDescriptor>(instances, out var descriptor))
            extra["map"] = descriptor.MapLumpName;

        var sim = lookup.FindService<LevelSimulation>(instances);

        if (sim != null)
        {
            extra["levelTime"] = sim.LevelTime;
            extra["simMs"] = Math.Round(sim.LastTickMs, 3);
        }

        CollectLevelRenderMetrics(instances, extra);
        CollectLevelEntMetrics(instances, extra);
    }

    private void CollectLevelRenderMetrics(ReadOnlySpan<InjectorScopeInstance> instances, Dictionary<string, object?> extra)
    {
        var bsp = lookup.FindService<LevelBspRenderer>(instances);
        var segs = lookup.FindService<BspSegPass>(instances);
        var planes = lookup.FindService<BspPlanePass>(instances);
        var sprites = lookup.FindService<BspSpritePass>(instances);

        if (bsp != null)
        {
            extra["renderMs"] = Math.Round(bsp.LastRenderMs, 3);
            extra["subsectors"] = bsp.LastSubsectorCount;
        }

        if (segs != null)
        {
            extra["drawSegs"] = segs.DrawSegs.Count;
            extra["openings"] = segs.Openings.Count;
        }

        if (planes != null)
        {
            extra["visplanes"] = planes.ActivePlaneCount;
            extra["visplanePool"] = planes.PoolCount;
        }

        if (sprites != null)
            extra["visSprites"] = sprites.VisibleSpriteCount;
    }

    private void CollectLevelEntMetrics(ReadOnlySpan<InjectorScopeInstance> instances, Dictionary<string, object?> extra)
    {
        var map = lookup.FindService<LevelMap>(instances);
        var arena = lookup.FindService<LevelEntArena>(instances);
        var mobjs = lookup.FindService<LevelMobjBag>(instances);
        var sectorThinkers = lookup.FindService<LevelSectorThinkerBag>(instances);

        if (arena != null)
            extra["ents"] = arena.Allocated;

        if (mobjs != null)
        {
            extra["mobjs"] = mobjs.Count;
            extra["aliveMonsters"] = CountAliveMonsters(mobjs);
        }

        if (sectorThinkers != null)
            extra["sectorThinkers"] = sectorThinkers.Count;

        if (map != null)
        {
            extra["sectors"] = map.Sectors.Length;
            extra["linedefs"] = map.Linedefs.Length;
        }
    }

    private static int CountAliveMonsters(LevelMobjBag mobjs)
    {
        var count = 0;

        foreach (var mo in mobjs.Ents)
        {
            if ((mo.Flags & DoomMobjFlags.CountKill) != 0 && mo.Health > 0)
                count++;
        }

        return count;
    }
}

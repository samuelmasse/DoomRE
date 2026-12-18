namespace DoomRE;

/// <summary>Exposes DoomRE inspection sections for App, World, and Level scopes.</summary>
public class DoomREBridgeSections(DoomREBridgeLookup lookup, DoomREBridgeLevelSections levelSections) : IBridgeSectionProvider
{
    /// <inheritdoc />
    public void CollectSections(InjectorScope scope, List<BridgeSectionInfo> sections)
    {
        if (scope is AppScope)
        {
            sections.Add(new("wad", "WAD & IWADs", "mixed"));
            sections.Add(new("runtime", "Runtime", "kv"));
            return;
        }

        if (scope is WorldScope)
        {
            sections.Add(new("session", "Session", "kv"));
            sections.Add(new("players", "Players", "mixed"));
            return;
        }

        if (scope is LevelScope)
        {
            sections.Add(new("level", "Level", "kv"));
            sections.Add(new("monsters", "Monsters", "mixed"));
            sections.Add(new("sectors", "Sectors", "mixed"));
        }
    }

    /// <inheritdoc />
    public bool TryInspect(InjectorScope scope, long scopeId, string sectionName, out BridgeSectionData data)
    {
        if (scope is AppScope app)
            return TryInspectApp(app, scopeId, sectionName, out data);

        if (scope is WorldScope world)
            return TryInspectWorld(world, scopeId, sectionName, out data);

        if (scope is LevelScope level)
            return levelSections.TryInspect(level, scopeId, sectionName, out data);

        data = null!;
        return false;
    }

    private bool TryInspectApp(AppScope app, long scopeId, string name, out BridgeSectionData data)
    {
        if (IsName(name, "wad"))
        {
            data = new(scopeId, "wad", "WAD & IWADs", "mixed", BuildWadPayload(app));
            return true;
        }

        if (IsName(name, "runtime"))
        {
            data = new(scopeId, "runtime", "Runtime", "kv", BuildRuntimePayload(app));
            return true;
        }

        data = null!;
        return false;
    }

    private bool TryInspectWorld(WorldScope world, long scopeId, string name, out BridgeSectionData data)
    {
        if (IsName(name, "session"))
        {
            data = new(scopeId, "session", "Session", "kv", BuildSessionPayload(world));
            return true;
        }

        if (IsName(name, "players"))
        {
            data = new(scopeId, "players", "Players", "mixed", BuildPlayersPayload(world));
            return true;
        }

        data = null!;
        return false;
    }

    private object BuildWadPayload(AppScope app)
    {
        var instances = app.SnapshotInstances();
        var wad = lookup.FindService<AppWadContent>(instances);
        var install = lookup.FindService<AppInstallation>(instances);
        var summary = BuildWadSummary(wad);
        var iwadRows = BuildDiscoveredIwadRows(install, wad);
        var demoRows = BuildBuiltInDemoRows(wad);

        return new
        {
            summary,
            tables = new object[]
            {
                new { title = "Discovered IWADs", columns = new[] { "File", "Source", "State", "Path" }, rows = iwadRows },
                new { title = "Built-in Demos", columns = new[] { "Lump", "Version", "Map", "Skill", "Tics" }, rows = demoRows },
            },
        };
    }

    private static Dictionary<string, object?> BuildWadSummary(AppWadContent? wad)
    {
        if (wad == null || !wad.IsLoaded)
            return new() { ["Status"] = "No IWAD loaded" };

        return new()
        {
            ["Game"] = wad.Identity.DisplayName,
            ["Mode"] = wad.Identity.Mode.ToString(),
            ["Mission"] = wad.Identity.Mission.ToString(),
            ["IwadPath"] = wad.IwadPath,
            ["Lumps"] = wad.Archive.LumpCount,
            ["Textures"] = wad.Textures.TextureCount,
            ["Flats"] = wad.Textures.FlatCount,
            ["Sprites"] = wad.Sprites.SpriteCount,
            ["GenMidi"] = wad.GenMidi != null,
        };
    }

    private static List<object[]> BuildDiscoveredIwadRows(AppInstallation? install, AppWadContent? wad)
    {
        List<object[]> rows = [];

        if (install == null)
            return rows;

        foreach (var entry in install.DiscoverIwads())
        {
            var active = wad != null && string.Equals(wad.IwadPath, entry.FullPath, StringComparison.OrdinalIgnoreCase);
            rows.Add([entry.FileName, entry.SourceGroup, active ? "Active" : "", entry.FullPath]);
        }

        return rows;
    }

    private static List<object[]> BuildBuiltInDemoRows(AppWadContent? wad)
    {
        List<object[]> rows = [];

        if (wad == null || !wad.IsLoaded)
            return rows;

        for (var d = 1; d <= 4; d++)
        {
            var lump = $"DEMO{d}";
            var idx = wad.Archive.FindLump(lump);

            if (idx < 0)
                continue;

            var parsed = WadDemo.Parse(wad.Archive.GetBytes(idx));
            var mapName = wad.Identity.Mode == DoomGameMode.Commercial
                ? $"MAP{parsed.Map:00}"
                : $"E{parsed.Episode}M{parsed.Map}";
            rows.Add([lump, $"v{parsed.Version}", mapName, ((DoomSkill)parsed.Skill).ToString(), parsed.Tics.Length]);
        }

        return rows;
    }

    private Dictionary<string, object?> BuildRuntimePayload(AppScope app)
    {
        var instances = app.SnapshotInstances();
        var settings = lookup.FindService<AppUserSettings>(instances);
        var presenter = lookup.FindService<AppVulkanPresenter>(instances);
        var audio = lookup.FindService<AppAudio>(instances);
        var net = lookup.FindService<NetLockstepSession>(instances);
        var options = lookup.FindService<AppLaunchOptions>(instances);

        return new()
        {
            ["ScreenBlocks"] = settings?.ScreenBlocks ?? 0,
            ["GammaLevel"] = settings?.GammaLevel ?? 0,
            ["SfxVolume"] = settings?.SfxVolume ?? 0,
            ["MusicVolume"] = settings?.MusicVolume ?? 0,
            ["MouseSensitivity"] = settings?.MouseSensitivity ?? 0,
            ["AlwaysRun"] = settings?.AlwaysRun ?? false,
            ["ShowMessages"] = settings?.ShowMessages ?? false,
            ["Framebuffer"] = presenter != null ? $"{presenter.FramebufferSize.X}x{presenter.FramebufferSize.Y}" : "n/a",
            ["PaletteIndex"] = presenter?.LastPaletteIndex ?? 0,
            ["AudioOpen"] = audio?.IsOpen ?? false,
            ["ActiveMusic"] = audio?.ActiveMusicLump ?? "none",
            ["ActiveSfxChannels"] = audio?.CountActiveSfxChannels() ?? 0,
            ["CachedDmxSounds"] = audio?.CachedSfxCount ?? 0,
            ["NetActive"] = net?.IsActive ?? false,
            ["NetRole"] = net is { IsActive: true } ? (net.IsHost ? "Host" : "Client") : "Offline",
            ["NetPlayers"] = net is { IsActive: true } ? net.PlayerCount : 1,
            ["ConsistencyFailures"] = net?.ConsistencyFailures ?? 0,
            ["TimeDemo"] = options?.TimeDemo ?? false,
            ["DemoSpeed"] = options?.DemoSpeed ?? 1,
        };
    }

    private Dictionary<string, object?> BuildSessionPayload(WorldScope world)
    {
        var instances = world.SnapshotInstances();
        var session = lookup.FindService<WorldSession>(instances);

        if (session == null)
            return new() { ["Status"] = "Unavailable" };

        var random = lookup.FindService<WorldRandom>(instances);
        var simClock = lookup.FindService<WorldSimulationClock>(instances);
        var demo = lookup.FindService<WorldDemoRunner>(instances);
        var intermission = lookup.FindService<WorldIntermissionRunner>(instances);
        var finale = lookup.FindService<WorldFinaleRunner>(instances);
        var st = session.State;

        return new()
        {
            ["GameState"] = st.GameState.ToString(),
            ["Map"] = ResolveMapTitle(world, st),
            ["Episode"] = st.Episode,
            ["MapNumber"] = st.Map,
            ["Skill"] = st.Rules.Skill.ToString(),
            ["GameTic"] = st.Totals.GameTic,
            ["ElapsedSeconds"] = Math.Round(st.Totals.GameTic / (double)WorldSession.TicRate, 2),
            ["Paused"] = st.IsPaused || (simClock?.IsPaused ?? false),
            ["TimeScale"] = simClock?.Speed ?? 1f,
            ["RngSimIndex"] = random?.SimulationIndex ?? 0,
            ["RngLocalIndex"] = random?.LocalIndex ?? 0,
            ["Demo"] = FormatDemoStatus(demo),
            ["ConsolePlayer"] = st.Totals.ConsolePlayer,
            ["DisplayPlayer"] = st.Totals.DisplayPlayer,
            ["TotalKills"] = st.Totals.TotalKills,
            ["TotalItems"] = st.Totals.TotalItems,
            ["TotalSecrets"] = st.Totals.TotalSecrets,
            ["NoMonsters"] = st.Rules.NoMonsters,
            ["FastMonsters"] = st.Rules.FastMonsters,
            ["RespawnMonsters"] = st.Rules.RespawnMonsters,
            ["Deathmatch"] = st.Rules.Deathmatch,
            ["IntermissionStage"] = intermission != null && st.GameState == DoomGameState.Intermission
                ? intermission.Stage.ToString()
                : "-",
            ["FinaleStage"] = finale != null && st.GameState == DoomGameState.Finale ? finale.Stage : -1,
        };
    }

    private string ResolveMapTitle(WorldScope world, in WorldSessionState st)
    {
        var app = lookup.FindAncestorScope<AppScope>(world);
        var wad = app != null ? lookup.FindService<AppWadContent>(app) : null;
        var catalog = app != null ? lookup.FindService<AppGameCatalog>(app) : null;
        return wad != null && catalog != null && wad.IsLoaded
            ? catalog.GetMapTitle(wad.Identity, st.Episode, st.Map)
            : $"E{st.Episode}M{st.Map}";
    }

    private static string FormatDemoStatus(WorldDemoRunner? demo) => demo == null
        ? "Off"
        : demo.IsPlaying && demo.ActiveDemo != null ? $"Playing ({demo.TicCursor}/{demo.ActiveDemo.Tics.Length})"
        : demo.IsRecording ? $"Recording ({demo.RecordedTicCount} tics)"
        : "Idle";

    private object BuildPlayersPayload(WorldScope world)
    {
        var session = lookup.FindService<WorldSession>(world);

        if (session == null)
            return new { summary = new Dictionary<string, object?> { ["Status"] = "Unavailable" }, tables = (object[])[] };

        List<object[]> rows = [];
        var activeCount = 0;

        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            if (!session.PlayersInGame[i])
                continue;

            activeCount++;
            var p = session.Players[i];
            var c = p.Data.Combat;
            var m = p.Data.Meta;
            var ammo = $"Bul {p.Ammo[0]} · Shl {p.Ammo[1]} · Cel {p.Ammo[2]} · Rkt {p.Ammo[3]}";
            rows.Add([
                $"P{i + 1}",
                c.LifeState.ToString(),
                c.Health,
                $"{c.ArmorPoints} (T{c.ArmorType})",
                c.ReadyWeapon.ToString(),
                FormatKeys(p),
                FormatPowers(p),
                m.Cheats == DoomCheatFlags.None ? "-" : m.Cheats.ToString(),
                $"{m.KillCount}/{m.ItemCount}/{m.SecretCount}",
                ammo,
            ]);
        }

        var summary = new Dictionary<string, object?>
        {
            ["ActivePlayers"] = activeCount,
            ["ConsolePlayer"] = $"P{session.State.Totals.ConsolePlayer + 1}",
            ["DisplayPlayer"] = $"P{session.State.Totals.DisplayPlayer + 1}",
        };
        var columns = new[] { "Slot", "State", "HP", "Armor", "Weapon", "Keys", "Powerups", "Cheats", "K/I/S", "Ammo" };
        return new { summary, tables = new object[] { new { title = "Active Players", columns, rows } } };
    }

    private static string FormatKeys(WorldPlayerSession p)
    {
        ReadOnlySpan<string> labels = ["BC", "YC", "RC", "BS", "YS", "RS"];
        List<string> owned = [];

        for (var i = 0; i < labels.Length && i < p.Cards.Length; i++)
        {
            if (p.Cards[i])
                owned.Add(labels[i]);
        }

        return owned.Count == 0 ? "-" : string.Join(' ', owned);
    }

    private static string FormatPowers(WorldPlayerSession p)
    {
        ReadOnlySpan<string> labels = ["Invuln", "Berserk", "Invis", "RadSuit", "AllMap", "LiteAmp"];
        List<string> active = [];

        for (var i = 0; i < labels.Length && i < p.Powers.Length; i++)
        {
            if (p.Powers[i] > 0)
                active.Add(p.Powers[i] > 1 ? $"{labels[i]}({p.Powers[i] / WorldSession.TicRate}s)" : labels[i]);
        }

        return active.Count == 0 ? "-" : string.Join(", ", active);
    }

    private static bool IsName(string actual, string expected) =>
        actual.Equals(expected, StringComparison.OrdinalIgnoreCase);
}

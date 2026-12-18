namespace DoomRE;

/// <summary>AlvorBridge action provider for IWAD switching, map warps, demos, saves, settings, and level actions.</summary>
public class DoomREBridgeActions(DoomREBridgeLookup lookup, DoomREBridgeLevelActions levelActions) : IBridgeActionProvider
{
    /// <inheritdoc />
    public void CollectActions(List<BridgeActionInfo> actions)
    {
        var iwads = CollectIwadNames();
        actions.Add(new("switch_iwad", "Switch active IWAD and reload palettes/caches", "Campaign", [
            new("iwad", iwads.Length > 0 ? "enum" : "string", true, "IWAD filename or full path", iwads.Length > 0 ? iwads : null),
        ]));

        var maps = CollectMapNames();
        actions.Add(new("warp_map", "Start or warp directly to a map in the active IWAD", "Campaign", [
            new("map", maps.Length > 0 ? "enum" : "string", true, "Map lump name (e.g. E1M1 or MAP01)", maps.Length > 0 ? maps : null),
            new("skill", "enum", false, "Optional skill level", ["Baby", "Easy", "Medium", "Hard", "Nightmare"]),
        ]));

        var demos = CollectDemoNames();
        actions.Add(new("play_demo", "Play a built-in DEMO1..4 lump or external .lmp file", "Campaign", [
            new("demo", demos.Length > 0 ? "enum" : "string", true, "Demo lump name or .lmp path", demos.Length > 0 ? demos : null),
        ]));

        actions.Add(new("return_to_title", "Unload active world and return to the attract loop", "Campaign", []));
        actions.Add(new("save_slot", "Save current level to save slot 0..5", "Campaign", [
            new("slot", "int", false, "Save slot index (0..5, default 0)", null),
        ]));
        actions.Add(new("load_slot", "Load save slot 0..5 into a fresh world", "Campaign", [
            new("slot", "int", false, "Save slot index (0..5, default 0)", null),
        ]));
        actions.Add(new("set_video", "Adjust classic viewport screen blocks (3..11) and gamma (0..4)", "Settings", [
            new("screenBlocks", "int", false, "Screen blocks (3..11; 10 = status bar, 11 = full screen)", null),
            new("gamma", "int", false, "PLAYPAL gamma correction level (0..4)", null),
        ]));
        actions.Add(new("play_music", "Start playing a WAD MUS/MIDI music lump", "Settings", [
            new("lump", "string", true, "Music lump name (e.g. D_E1M1, D_RUNNIN, D_INTER)", null),
        ]));

        if (lookup.FindActiveScope<LevelScope>() != null)
            levelActions.CollectActions(actions);
    }

    /// <inheritdoc />
    public bool TryInvoke(string name, JsonElement args, out BridgeActionResult result)
    {
        switch (name.ToLowerInvariant())
        {
            case "switch_iwad": result = RunSwitchIwad(args); return true;
            case "warp_map": result = RunWarpMap(args); return true;
            case "play_demo": result = RunPlayDemo(args); return true;
            case "return_to_title": result = RunReturnToTitle(); return true;
            case "save_slot": result = RunSaveSlot(args); return true;
            case "load_slot": result = RunLoadSlot(args); return true;
            case "set_video": result = RunSetVideo(args); return true;
            case "play_music": result = RunPlayMusic(args); return true;
            default: return levelActions.TryInvoke(name, args, out result);
        }
    }

    private BridgeActionResult RunSwitchIwad(JsonElement args)
    {
        var lifecycle = FindAppService<AppWorldLifecycle>();
        var install = FindAppService<AppInstallation>();

        if (lifecycle == null || install == null)
            return new(false, "AppScope is not active.", null);

        var query = lookup.GetString(args, "iwad")?.Trim();

        if (string.IsNullOrWhiteSpace(query))
            return new(false, "Missing required string parameter 'iwad'.", null);

        var path = File.Exists(query) ? Path.GetFullPath(query) : ResolveDiscoveredIwad(install, query);

        if (path == null)
            return new(false, $"Could not find IWAD matching '{query}'.", null);

        lifecycle.SwitchIwad(path);
        var wad = FindAppService<AppWadContent>();
        return new(true, $"Switched IWAD to {wad?.Identity.DisplayName ?? Path.GetFileName(path)}.", new { path });
    }

    private BridgeActionResult RunWarpMap(JsonElement args)
    {
        var lifecycle = FindAppService<AppWorldLifecycle>();
        var wad = FindAppService<AppWadContent>();

        if (lifecycle == null || wad == null || !wad.IsLoaded)
            return new(false, "No loaded IWAD in AppScope.", null);

        var mapText = lookup.GetString(args, "map")?.Trim();

        if (string.IsNullOrWhiteSpace(mapText) || !TryParseMapLump(mapText, wad.Identity.Mode, out var ep, out var map))
            return new(false, $"Invalid map '{mapText}'. Expected E1M1..E4M9 or MAP01..MAP32.", null);

        var lump = wad.Identity.Mode == DoomGameMode.Commercial ? $"MAP{map:00}" : $"E{ep}M{map}";

        if (wad.Archive.FindLump(lump) < 0)
            return new(false, $"Map lump '{lump}' does not exist in {wad.Identity.DisplayName}.", null);

        var skillText = lookup.GetString(args, "skill");
        var skill = DoomSkill.Hard;
        var hasExplicitSkill = !string.IsNullOrWhiteSpace(skillText) && Enum.TryParse(skillText, true, out skill);

        if (lifecycle.ActiveWorld != null && !hasExplicitSkill)
        {
            lifecycle.LoadLevel(ep, map);
            return new(true, $"Warped to {lump}.", new { map = lump, episode = ep, mapNumber = map });
        }

        lifecycle.StartNewGame(skill, ep, map);
        return new(true, $"Started {lump} on {skill}.", new { map = lump, skill = skill.ToString() });
    }

    private BridgeActionResult RunPlayDemo(JsonElement args)
    {
        var lifecycle = FindAppService<AppWorldLifecycle>();
        var wad = FindAppService<AppWadContent>();

        if (lifecycle == null || wad == null || !wad.IsLoaded)
            return new(false, "No loaded IWAD in AppScope.", null);

        var query = lookup.GetString(args, "demo")?.Trim();

        if (string.IsNullOrWhiteSpace(query))
            return new(false, "Missing required string parameter 'demo'.", null);

        WadDemo? demo = null;
        var tasCandidate = Path.Combine("out", "tas", query);

        if (File.Exists(query))
            demo = WadDemo.Parse(File.ReadAllBytes(query));
        else if (File.Exists(tasCandidate))
            demo = WadDemo.Parse(File.ReadAllBytes(tasCandidate));
        else
        {
            var lumpIdx = wad.Archive.FindLump(Path.GetFileNameWithoutExtension(query));

            if (lumpIdx >= 0)
                demo = WadDemo.Parse(wad.Archive.GetBytes(lumpIdx));
        }

        if (demo == null)
            return new(false, $"Could not find demo lump or file '{query}'.", null);

        lifecycle.StartDemoPlayback(demo);
        return new(true, $"Playing demo '{query}' ({demo.Tics.Length} tics, E{demo.Episode}M{demo.Map}).",
            new { demo = query, tics = demo.Tics.Length, episode = demo.Episode, map = demo.Map });
    }

    private BridgeActionResult RunReturnToTitle()
    {
        var lifecycle = FindAppService<AppWorldLifecycle>();

        if (lifecycle == null)
            return new(false, "AppScope is not active.", null);

        lifecycle.ShowDemoScreen();
        return new(true, "Returned to title attract loop.", null);
    }

    private BridgeActionResult RunSaveSlot(JsonElement args)
    {
        var lifecycle = FindAppService<AppWorldLifecycle>();

        if (lifecycle == null || lifecycle.ActiveLevel == null)
            return new(false, "No active level to save.", null);

        var slot = lookup.TryGetInt(args, "slot", out var parsed) ? Math.Clamp(parsed, 0, AppSavePaths.SlotCount - 1) : 0;
        lifecycle.SaveSlot(slot);
        return new(true, $"Saved game to slot {slot}.", new { slot });
    }

    private BridgeActionResult RunLoadSlot(JsonElement args)
    {
        var lifecycle = FindAppService<AppWorldLifecycle>();
        var savePaths = FindAppService<AppSavePaths>();

        if (lifecycle == null || savePaths == null)
            return new(false, "AppScope is not active.", null);

        var slot = lookup.TryGetInt(args, "slot", out var parsed) ? Math.Clamp(parsed, 0, AppSavePaths.SlotCount - 1) : 0;

        if (!File.Exists(savePaths.GetSlotPath(slot)))
            return new(false, $"Save slot {slot} is empty.", null);

        lifecycle.LoadSlot(slot);
        return new(true, $"Loaded save slot {slot}.", new { slot });
    }

    private BridgeActionResult RunSetVideo(JsonElement args)
    {
        var settings = FindAppService<AppUserSettings>();

        if (settings == null)
            return new(false, "AppUserSettings unavailable.", null);

        if (lookup.TryGetInt(args, "screenBlocks", out var blocks))
            settings.ScreenBlocks = blocks;

        if (lookup.TryGetInt(args, "gamma", out var gamma))
            settings.GammaLevel = gamma;

        return new(true, $"Video set to screenBlocks={settings.ScreenBlocks}, gamma={settings.GammaLevel}.",
            new { screenBlocks = settings.ScreenBlocks, gamma = settings.GammaLevel });
    }

    private BridgeActionResult RunPlayMusic(JsonElement args)
    {
        var audio = FindAppService<AppAudio>();
        var wad = FindAppService<AppWadContent>();

        if (audio == null || wad == null || !wad.IsLoaded)
            return new(false, "Audio or WAD unavailable.", null);

        var lump = lookup.GetString(args, "lump")?.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(lump) || wad.Archive.FindLump(lump) < 0)
            return new(false, $"Music lump '{lump}' not found in active WAD.", null);

        audio.PlayMusic(lump, true);
        return new(true, $"Playing music lump '{lump}'.", new { lump });
    }

    private T? FindAppService<T>() where T : class
    {
        var app = lookup.FindActiveScope<AppScope>();
        return app != null ? lookup.FindService<T>(app) : null;
    }

    private string? ResolveDiscoveredIwad(AppInstallation install, string query)
    {
        foreach (var entry in install.DiscoverIwads())
        {
            if (entry.FileName.Equals(query, StringComparison.OrdinalIgnoreCase)
                || entry.FullPath.Equals(query, StringComparison.OrdinalIgnoreCase))
                return entry.FullPath;
        }

        return null;
    }

    private bool TryParseMapLump(string raw, DoomGameMode mode, out int episode, out int map)
    {
        var upper = raw.ToUpperInvariant();

        if (upper.StartsWith("MAP", StringComparison.Ordinal) && int.TryParse(upper[3..], CultureInfo.InvariantCulture, out map))
        {
            episode = 1;
            return map is >= 1 and <= 32;
        }

        if (upper.Length >= 4 && upper[0] == 'E' && upper[2] == 'M'
            && int.TryParse(upper.AsSpan(1, 1), CultureInfo.InvariantCulture, out episode)
            && int.TryParse(upper.AsSpan(3), CultureInfo.InvariantCulture, out map))
            return episode is >= 1 and <= 4 && map is >= 1 and <= 9;

        if (mode == DoomGameMode.Commercial && int.TryParse(upper, CultureInfo.InvariantCulture, out map))
        {
            episode = 1;
            return map is >= 1 and <= 32;
        }

        episode = 0;
        map = 0;
        return false;
    }

    private string[] CollectIwadNames()
    {
        var install = FindAppService<AppInstallation>();

        if (install == null)
            return [];

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> names = [];

        foreach (var entry in install.DiscoverIwads())
        {
            if (seen.Add(entry.FileName))
                names.Add(entry.FileName);
        }

        return [.. names];
    }

    private string[] CollectMapNames()
    {
        var wad = FindAppService<AppWadContent>();

        if (wad == null || !wad.IsLoaded)
            return [];

        List<string> maps = [];
        var maxEp = wad.Identity.Mode == DoomGameMode.Commercial ? 1 : wad.Identity.EpisodeCount;
        var maxMap = wad.Identity.Mode == DoomGameMode.Commercial ? 32 : 9;

        for (var ep = 1; ep <= maxEp; ep++)
        {
            for (var m = 1; m <= maxMap; m++)
            {
                var name = wad.Identity.Mode == DoomGameMode.Commercial ? $"MAP{m:00}" : $"E{ep}M{m}";

                if (wad.Archive.FindLump(name) >= 0)
                    maps.Add(name);
            }
        }

        return [.. maps];
    }

    private string[] CollectDemoNames()
    {
        var wad = FindAppService<AppWadContent>();
        List<string> names = [];

        if (wad != null && wad.IsLoaded)
        {
            for (var d = 1; d <= 4; d++)
            {
                var lump = $"DEMO{d}";

                if (wad.Archive.FindLump(lump) >= 0)
                    names.Add(lump);
            }
        }

        var tasDir = Path.Combine("out", "tas");

        if (Directory.Exists(tasDir))
        {
            foreach (var file in Directory.GetFiles(tasDir, "*.lmp"))
                names.Add(Path.GetFileName(file));
        }

        return [.. names];
    }
}

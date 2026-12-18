namespace DoomRE;

/// <summary>Player cheat, teleport, spawning, combat, exit, and automap dev actions for active <see cref="LevelScope"/> sessions.</summary>
public class DoomREBridgeLevelActions(DoomREBridgeLookup lookup)
{
    private static readonly string[] CommonSpawnTypes =
    [
        "MT_POSSESSED", "MT_SHOTGUY", "MT_CHAINGUY", "MT_TROOP", "MT_SERGEANT", "MT_SHADOWS",
        "MT_SKULL", "MT_HEAD", "MT_KNIGHT", "MT_BRUISER", "MT_BABY", "MT_PAIN",
        "MT_UNDEAD", "MT_FATSO", "MT_VILE", "MT_CYBORG", "MT_SPIDER", "MT_BARREL",
        "MT_SHOTGUN", "MT_SUPERSHOTGUN", "MT_CHAINGUN", "MT_MEGA", "MT_INV",
    ];

    /// <summary>Appends level-scoped player, combat, and automap dev actions.</summary>
    public void CollectActions(List<BridgeActionInfo> actions)
    {
        actions.Add(new("toggle_god", "Toggle IDDQD god mode for console player", "Player", []));
        actions.Add(new("toggle_noclip", "Toggle IDCLIP no-clipping mode for console player", "Player", []));
        actions.Add(new("give_all", "Grant full armor, weapons, ammo, and optionally keys (IDKFA/IDFA)", "Player", [
            new("keys", "bool", false, "Include all keycards and skull keys (default true)", null),
        ]));
        actions.Add(new("toggle_powerup", "Toggle an IDBEHOLD powerup on the console player", "Player", [
            new("powerup", "enum", true, "Powerup type",
                ["Invulnerability", "Strength", "Invisibility", "IronFeet", "AllMap", "Infrared"]),
        ]));
        actions.Add(new("set_vitals", "Set console player health and/or armor directly", "Player", [
            new("health", "int", false, "Health points (1..200)", null),
            new("armor", "int", false, "Armor points (0..200)", null),
            new("armorType", "int", false, "Armor class (1 = green, 2 = blue)", null),
        ]));
        actions.Add(new("teleport_player", "Teleport console player to DOOM map coordinates", "Player", [
            new("x", "float", true, "Map X coordinate", null),
            new("y", "float", true, "Map Y coordinate", null),
            new("z", "float", false, "Optional map Z coordinate (defaults to sector floor)", null),
            new("angleDeg", "float", false, "Optional facing angle in degrees (0 = East, 90 = North)", null),
        ]));
        actions.Add(new("spawn_mobj", "Spawn a DOOM mobj in front of the player or at explicit coordinates", "Level", [
            new("type", "enum", true, "DoomMobjType name (e.g. MT_TROOP, MT_CYBORG, MT_BARREL)", CommonSpawnTypes),
            new("distance", "float", false, "Distance in front of player when x/y omitted (default 128)", null),
            new("x", "float", false, "Optional explicit map X coordinate", null),
            new("y", "float", false, "Optional explicit map Y coordinate", null),
            new("angleDeg", "float", false, "Optional facing angle in degrees", null),
        ]));
        actions.Add(new("kill_monsters", "Kill all live monsters on the map or within an optional radius", "Level", [
            new("radius", "float", false, "Optional radius in map units around player", null),
        ]));
        actions.Add(new("exit_level", "Trigger normal or secret level exit immediately", "Level", [
            new("secret", "bool", false, "Use secret exit (default false)", null),
        ]));
        actions.Add(new("set_automap", "Show/hide the automap or set IDDT cheat reveal level (0..2)", "Level", [
            new("active", "bool", false, "Show or hide automap", null),
            new("cheatLevel", "int", false, "IDDT reveal level (0 = normal, 1 = lines, 2 = lines + things)", null),
        ]));
    }

    /// <summary>Dispatches one level-scoped dev action.</summary>
    public bool TryInvoke(string name, JsonElement args, out BridgeActionResult result)
    {
        switch (name.ToLowerInvariant())
        {
            case "toggle_god": result = RunToggleGod(); return true;
            case "toggle_noclip": result = RunToggleNoClip(); return true;
            case "give_all": result = RunGiveAll(args); return true;
            case "toggle_powerup": result = RunTogglePowerup(args); return true;
            case "set_vitals": result = RunSetVitals(args); return true;
            case "teleport_player": result = RunTeleportPlayer(args); return true;
            case "spawn_mobj": result = RunSpawnMobj(args); return true;
            case "kill_monsters": result = RunKillMonsters(args); return true;
            case "exit_level": result = RunExitLevel(args); return true;
            case "set_automap": result = RunSetAutomap(args); return true;
            default:
                result = null!;
                return false;
        }
    }

    private BridgeActionResult RunToggleGod()
    {
        if (!TryGetPlayerServices(out var cheats, out var player))
            return new(false, "No active level or player.", null);

        var active = cheats.ToggleGodMode(player);
        return new(true, active ? "God mode enabled (IDDQD)." : "God mode disabled.", new { godMode = active });
    }

    private BridgeActionResult RunToggleNoClip()
    {
        if (!TryGetPlayerServices(out var cheats, out var player))
            return new(false, "No active level or player.", null);

        var active = cheats.ToggleNoClip(player);
        return new(true, active ? "NoClip enabled (IDCLIP)." : "NoClip disabled.", new { noClip = active });
    }

    private BridgeActionResult RunGiveAll(JsonElement args)
    {
        if (!TryGetPlayerServices(out var cheats, out var player))
            return new(false, "No active level or player.", null);

        var withKeys = !lookup.TryGetBool(args, "keys", out var explicitKeys) || explicitKeys;
        cheats.GiveFullArsenal(player, withKeys);
        return new(true, withKeys ? "Granted full arsenal and keys (IDKFA)." : "Granted full arsenal without keys (IDFA).",
            new { keys = withKeys });
    }

    private BridgeActionResult RunTogglePowerup(JsonElement args)
    {
        if (!TryGetPlayerServices(out var cheats, out var player))
            return new(false, "No active level or player.", null);

        var name = lookup.GetString(args, "powerup")?.Trim();

        if (string.IsNullOrWhiteSpace(name) || !Enum.TryParse<DoomPowerType>(name, true, out var power))
            return new(false, $"Unknown powerup '{name}'.", null);

        var active = cheats.TogglePowerup(player, power);
        return new(true, $"{power} {(active ? "enabled" : "disabled")}.", new { powerup = power.ToString(), active });
    }

    private BridgeActionResult RunSetVitals(JsonElement args)
    {
        var level = lookup.FindActiveScope<LevelScope>();

        if (level == null || !lookup.TryGetConsolePlayer(level, out _, out var player, out var mo))
            return new(false, "No live console player.", null);

        if (lookup.TryGetInt(args, "health", out var health))
        {
            var clamped = Math.Clamp(health, 1, 200);
            player.Data.Combat.Health = clamped;
            mo.Health = clamped;
        }

        if (lookup.TryGetInt(args, "armor", out var armor))
        {
            player.Data.Combat.ArmorPoints = Math.Clamp(armor, 0, 200);

            if (player.Data.Combat.ArmorPoints > 0 && player.Data.Combat.ArmorType == 0)
                player.Data.Combat.ArmorType = 1;
        }

        if (lookup.TryGetInt(args, "armorType", out var armorType))
            player.Data.Combat.ArmorType = Math.Clamp(armorType, 1, 2);

        return new(true, $"Player vitals: HP={player.Data.Combat.Health}, Armor={player.Data.Combat.ArmorPoints}.",
            new { health = player.Data.Combat.Health, armor = player.Data.Combat.ArmorPoints, armorType = player.Data.Combat.ArmorType });
    }

    private BridgeActionResult RunTeleportPlayer(JsonElement args)
    {
        var level = lookup.FindActiveScope<LevelScope>();

        if (level == null || !lookup.TryGetConsolePlayer(level, out _, out var player, out var mo))
            return new(false, "No live console player.", null);

        if (!lookup.TryGetFloat(args, "x", out var x) || !lookup.TryGetFloat(args, "y", out var y))
            return new(false, "Numeric parameters 'x' and 'y' are required.", null);

        var links = lookup.FindService<LevelThingLinks>(level);
        var map = lookup.FindService<LevelMap>(level);

        if (links == null || map == null)
            return new(false, "Level map services unavailable.", null);

        var fx = (int)MathF.Round(x * Fixed16.FracUnit);
        var fy = (int)MathF.Round(y * Fixed16.FracUnit);
        links.UnsetThingPosition(mo);
        mo.Position = (fx, fy, mo.Position.Z);
        links.SetThingPosition(mo);

        var sec = map.Sectors[mo.Sector].Metrics;
        mo.FloorZ = sec.FloorHeight;
        mo.CeilingZ = sec.CeilingHeight;
        var fz = lookup.TryGetFloat(args, "z", out var explicitZ) ? (int)MathF.Round(explicitZ * Fixed16.FracUnit) : sec.FloorHeight;
        mo.Position = (fx, fy, fz);
        mo.Momentum = Vec3i.Zero;

        if (lookup.TryGetFloat(args, "angleDeg", out var deg))
            mo.Angle = BamAngle.FromDegrees((int)MathF.Round(deg));

        player.Data.View.ViewZ = mo.Position.Z + player.Data.View.ViewHeight;
        return new(true, $"Teleported player to {lookup.FormatFixedPos(mo.Position)} (Sec {mo.Sector}).",
            new { x, y, z = fz * DoomREBridgeLookup.InvFracUnit, sector = mo.Sector });
    }

    private BridgeActionResult RunSpawnMobj(JsonElement args)
    {
        var level = lookup.FindActiveScope<LevelScope>();
        var spawner = level != null ? lookup.FindService<LevelMobjSpawner>(level) : null;

        if (level == null || spawner == null || !lookup.TryGetConsolePlayer(level, out _, out _, out var playerMo))
            return new(false, "No active level or player.", null);

        var typeName = lookup.GetString(args, "type")?.Trim();

        if (string.IsNullOrWhiteSpace(typeName) || !Enum.TryParse<DoomMobjType>(typeName, true, out var mobjType))
            return new(false, $"Unknown DoomMobjType '{typeName}'.", null);

        int fx;
        int fy;

        if (lookup.TryGetFloat(args, "x", out var x) && lookup.TryGetFloat(args, "y", out var y))
        {
            fx = (int)MathF.Round(x * Fixed16.FracUnit);
            fy = (int)MathF.Round(y * Fixed16.FracUnit);
        }
        else
        {
            var dist = lookup.TryGetFloat(args, "distance", out var d) ? d : 128f;
            var fwd = lookup.BamToForward(playerMo.Angle);
            fx = playerMo.Position.X + (int)MathF.Round(fwd.X * dist * Fixed16.FracUnit);
            fy = playerMo.Position.Y + (int)MathF.Round(fwd.Y * dist * Fixed16.FracUnit);
        }

        var info = DoomInfoCatalog.GetMobjInfo(mobjType);
        var z = (info.Flags & DoomMobjFlags.SpawnCeiling) != 0 ? LevelMobjSpawner.OnCeilingZ : LevelMobjSpawner.OnFloorZ;
        var spawned = spawner.SpawnMobj((fx, fy, z), mobjType);
        spawned.Angle = lookup.TryGetFloat(args, "angleDeg", out var deg)
            ? BamAngle.FromDegrees((int)MathF.Round(deg))
            : playerMo.Angle + BamAngle.Ang180;

        var label = lookup.FormatMobjName(mobjType, spawned.Sprite);
        return new(true, $"Spawned {label} (slot #{spawned.Slot}) at {lookup.FormatFixedPos(spawned.Position)}.",
            new { slot = spawned.Slot, type = mobjType.ToString(), sector = spawned.Sector });
    }

    private BridgeActionResult RunKillMonsters(JsonElement args)
    {
        var level = lookup.FindActiveScope<LevelScope>();
        var mobjs = level != null ? lookup.FindService<LevelMobjBag>(level) : null;
        var thinkers = level != null ? lookup.FindService<LevelThinkerOrder>(level) : null;
        var damage = level != null ? lookup.FindService<LevelDamage>(level) : null;

        if (level == null || mobjs == null || thinkers == null || damage == null)
            return new(false, "Level combat services unavailable.", null);

        var hasPlayer = lookup.TryGetConsolePlayer(level, out _, out _, out var playerMo);
        var hasRadius = lookup.TryGetFloat(args, "radius", out var radius) && radius > 0f && hasPlayer;
        var radiusSq = radius * radius;
        var playerPos = hasPlayer ? lookup.ToWorldPos(playerMo.Position) : Vec3.Zero;
        var sourceSlot = hasPlayer ? playerMo.Slot : -1;

        List<int> targets = [];

        foreach (var mo in mobjs.Ents)
        {
            if (mo.PlayerIndex >= 0 || mo.Health <= 0 || (mo.Flags & DoomMobjFlags.CountKill) == 0)
                continue;

            if (hasRadius)
            {
                var delta = lookup.ToWorldPos(mo.Position) - playerPos;

                if (delta.X * delta.X + delta.Y * delta.Y > radiusSq)
                    continue;
            }

            targets.Add(mo.Slot);
        }

        var killed = 0;

        for (var i = 0; i < targets.Count; i++)
        {
            if (thinkers.TryGet(targets[i], out var target) && target.Health > 0)
            {
                damage.DamageMobj(target, -1, sourceSlot, 10_000);
                killed++;
            }
        }

        return new(true, $"Killed {killed} monster(s).", new { killed });
    }

    private BridgeActionResult RunExitLevel(JsonElement args)
    {
        var level = lookup.FindActiveScope<LevelScope>();
        var specials = level != null ? lookup.FindService<LevelSectorSpecials>(level) : null;

        if (specials == null)
            return new(false, "No active level.", null);

        var secret = lookup.TryGetBool(args, "secret", out var parsed) && parsed;
        specials.ExitLevel(secret);
        return new(true, secret ? "Triggered secret level exit." : "Triggered normal level exit.", new { secret });
    }

    private BridgeActionResult RunSetAutomap(JsonElement args)
    {
        var level = lookup.FindActiveScope<LevelScope>();
        var automap = level != null ? lookup.FindService<LevelAutomap>(level) : null;

        if (level == null || automap == null || !lookup.TryGetConsolePlayer(level, out _, out var player, out _))
            return new(false, "Automap or player unavailable.", null);

        if (lookup.TryGetBool(args, "active", out var active))
            automap.SetActive(active, player);

        if (lookup.TryGetInt(args, "cheatLevel", out var cheat))
            automap.CheatLevel = cheat;

        return new(true, $"Automap active={automap.IsActive}, cheatLevel={automap.CheatLevel}.",
            new { active = automap.IsActive, cheatLevel = automap.CheatLevel });
    }

    private bool TryGetPlayerServices(out LevelCheatEngine cheats, out WorldPlayerSession player)
    {
        var level = lookup.FindActiveScope<LevelScope>();
        var foundCheats = level != null ? lookup.FindService<LevelCheatEngine>(level) : null;

        if (level != null && foundCheats != null && lookup.TryGetConsolePlayer(level, out _, out player, out _))
        {
            cheats = foundCheats;
            return true;
        }

        cheats = null!;
        player = null!;
        return false;
    }
}

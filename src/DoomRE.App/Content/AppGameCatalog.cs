namespace DoomRE;

/// <summary>Map titles, par times, sky textures, and finale metadata across Ultimate DOOM, DOOM II, TNT, and Plutonia.</summary>
[App]
public class AppGameCatalog
{
    private static readonly string[] Doom1MapNames =
    [
        "E1M1: Hangar", "E1M2: Nuclear Plant", "E1M3: Toxin Refinery", "E1M4: Command Control",
        "E1M5: Phobos Lab", "E1M6: Central Processing", "E1M7: Computer Station", "E1M8: Phobos Anomaly",
        "E1M9: Military Base",
        "E2M1: Deimos Anomaly", "E2M2: Containment Area", "E2M3: Refinery", "E2M4: Deimos Lab",
        "E2M5: Command Center", "E2M6: Halls of the Damned", "E2M7: Spawning Vats", "E2M8: Tower of Babel",
        "E2M9: Fortress of Mystery",
        "E3M1: Hell Keep", "E3M2: Slough of Despair", "E3M3: Pandemonium", "E3M4: House of Pain",
        "E3M5: Unholy Cathedral", "E3M6: Mt. Erebus", "E3M7: Limbo", "E3M8: Dis", "E3M9: Warrens",
        "E4M1: Hell Beneath", "E4M2: Perfect Hatred", "E4M3: Sever The Wicked", "E4M4: Unruly Evil",
        "E4M5: They Will Repent", "E4M6: Against Thee Wickedly", "E4M7: And Hell Followed",
        "E4M8: Unto The Cruel", "E4M9: Fear",
    ];

    private static readonly string[] Doom2MapNames =
    [
        "level 1: entryway", "level 2: underhalls", "level 3: the gantlet", "level 4: the focus",
        "level 5: the waste tunnels", "level 6: the crusher", "level 7: dead simple",
        "level 8: tricks and traps", "level 9: the pit", "level 10: refueling base",
        "level 11: 'o' of destruction!", "level 12: the factory", "level 13: downtown",
        "level 14: the inmost dens", "level 15: industrial zone", "level 16: suburbs",
        "level 17: tenements", "level 18: the courtyard", "level 19: the citadel", "level 20: gotcha!",
        "level 21: nirvana", "level 22: the catacombs", "level 23: barrels o' fun", "level 24: the chasm",
        "level 25: bloodfalls", "level 26: the abandoned mines", "level 27: monster condo",
        "level 28: the spirit world", "level 29: the living end", "level 30: icon of sin",
        "level 31: wolfenstein", "level 32: grosse",
    ];

    private static readonly string[] PlutoniaMapNames =
    [
        "level 1: congo", "level 2: well of souls", "level 3: aztec", "level 4: caged",
        "level 5: ghost town", "level 6: baron's lair", "level 7: caughtyard", "level 8: realm",
        "level 9: abattoire", "level 10: onslaught", "level 11: hunted", "level 12: speed",
        "level 13: the crypt", "level 14: genesis", "level 15: the twilight", "level 16: the omen",
        "level 17: compound", "level 18: neurosphere", "level 19: nme", "level 20: the death domain",
        "level 21: slayer", "level 22: impossible mission", "level 23: tombstone",
        "level 24: the final frontier", "level 25: the temple of darkness", "level 26: bunker",
        "level 27: anti-christ", "level 28: the sewers", "level 29: odyssey of noises",
        "level 30: the gateway of hell", "level 31: cyberden", "level 32: go 2 it",
    ];

    private static readonly string[] TntMapNames =
    [
        "level 1: system control", "level 2: human bbq", "level 3: power control", "level 4: wormhole",
        "level 5: hanger", "level 6: open season", "level 7: prison", "level 8: metal",
        "level 9: stronghold", "level 10: redemption", "level 11: storage facility", "level 12: crater",
        "level 13: nukage processing", "level 14: steel works", "level 15: dead zone",
        "level 16: deepest reaches", "level 17: processing area", "level 18: mill",
        "level 19: shipping/respawning", "level 20: central processing", "level 21: administration center",
        "level 22: habitat", "level 23: lunar mining project", "level 24: quarry", "level 25: baron's den",
        "level 26: ballistyx", "level 27: mount pain", "level 28: heck", "level 29: river styx",
        "level 30: last call", "level 31: pharaoh", "level 32: caribbean",
    ];

    private static readonly int[] Doom1ParSeconds =
    [
        30, 75, 120, 90, 165, 180, 180, 30, 165,
        90, 90, 90, 120, 90, 360, 240, 30, 170,
        90, 45, 90, 150, 90, 90, 165, 30, 135,
        90, 90, 90, 120, 90, 360, 240, 30, 170,
    ];

    private static readonly int[] Doom2ParSeconds =
    [
        30, 90, 120, 120, 90, 150, 120, 120, 270, 90,
        210, 150, 150, 150, 210, 150, 420, 150, 210, 150,
        240, 150, 180, 150, 150, 300, 330, 420, 300, 180,
        120, 30,
    ];

    /// <summary>Formats the canonical WAD map marker lump name (for example <c>E1M1</c> or <c>MAP01</c>).</summary>
    public string GetMapLumpName(DoomGameMode mode, int episode, int map) =>
        mode == DoomGameMode.Commercial ? $"MAP{map:00}" : $"E{episode}M{map}";

    /// <summary>Gets the display title for <paramref name="episode"/> and <paramref name="map"/>.</summary>
    public string GetMapTitle(WadGameIdentity identity, int episode, int map)
    {
        if (identity.Mode != DoomGameMode.Commercial)
        {
            var idx = (episode - 1) * 9 + (map - 1);
            return idx >= 0 && idx < Doom1MapNames.Length ? Doom1MapNames[idx] : $"E{episode}M{map}";
        }

        var mIdx = map - 1;
        var table = identity.Mission switch
        {
            DoomGameMission.Plutonia => PlutoniaMapNames,
            DoomGameMission.Tnt => TntMapNames,
            _ => Doom2MapNames,
        };
        return mIdx >= 0 && mIdx < table.Length ? table[mIdx] : $"MAP{map:00}";
    }

    /// <summary>Gets the sky wall texture name for <paramref name="episode"/> and <paramref name="map"/>.</summary>
    public string GetSkyTextureName(DoomGameMode mode, int episode, int map)
    {
        if (mode == DoomGameMode.Commercial)
            return map < 12 ? "SKY1" : map < 21 ? "SKY2" : "SKY3";

        return episode switch
        {
            1 => "SKY1",
            2 => "SKY2",
            3 => "SKY3",
            _ => "SKY4",
        };
    }

    /// <summary>Gets the par time in seconds for <paramref name="episode"/> and <paramref name="map"/>.</summary>
    public int GetParSeconds(DoomGameMode mode, int episode, int map)
    {
        if (mode == DoomGameMode.Commercial)
            return map >= 1 && map <= Doom2ParSeconds.Length ? Doom2ParSeconds[map - 1] : 180;

        var idx = (episode - 1) * 9 + (map - 1);
        return idx >= 0 && idx < Doom1ParSeconds.Length ? Doom1ParSeconds[idx] : 180;
    }

    /// <summary>Computes the next map number after finishing <paramref name="map"/> (0 indicates episode/game finale).</summary>
    public int GetNextMap(DoomGameMode mode, int episode, int map, bool secretExit)
    {
        if (mode == DoomGameMode.Commercial)
        {
            if (secretExit)
                return map == 15 ? 31 : map == 31 ? 32 : map + 1;

            return map switch
            {
                31 or 32 => 16,
                30 => 0,
                _ => map + 1,
            };
        }

        if (secretExit)
            return 9;

        if (map == 9)
        {
            return episode switch
            {
                1 => 4,
                2 => 6,
                3 => 7,
                _ => 3,
            };
        }

        return map >= 8 ? 0 : map + 1;
    }

    /// <summary>Gets the default music lump name (without the <c>D_</c> prefix) for a map.</summary>
    public string GetMapMusicName(DoomGameMode mode, int episode, int map)
    {
        if (mode == DoomGameMode.Commercial)
            return GetDoom2MusicName(map);

        if (episode == 4)
        {
            ReadOnlySpan<string> e4 = ["E3M4", "E3M2", "E3M3", "E1M5", "E2M7", "E2M4", "E2M6", "E2M5", "E1M9"];
            return map >= 1 && map <= 9 ? e4[map - 1] : "E3M4";
        }

        return $"E{Math.Clamp(episode, 1, 3)}M{Math.Clamp(map, 1, 9)}";
    }

    private static string GetDoom2MusicName(int map)
    {
        ReadOnlySpan<string> tracks =
        [
            "RUNNIN", "STALKS", "COUNTD", "BETWEE", "DOOM", "THE_DA", "SHAWN", "DDTBLU",
            "IN_CIT", "DEAD", "STLKS2", "THEDA2", "DOOM2", "DDTBL2", "RUNNI2", "DEAD2",
            "STLKS3", "ROMERO", "SHAWN2", "MESSAG", "COUNT2", "DDTBL3", "AMPIE", "THEDA3",
            "ADRIAN", "MESSG2", "ROMER2", "TENSE", "SHAWN3", "OPENIN", "EVIL", "ULTIMA",
        ];
        return map >= 1 && map <= tracks.Length ? tracks[map - 1] : "RUNNIN";
    }
}

namespace DoomRE;

/// <summary>Vanilla DOOM v1.9 golden end-state checkpoints for all 13 built-in IWAD demos and 6 DSDA full-game TASes.</summary>
public static class DemoGoldenCatalog
{
    private static readonly Dictionary<string, DemoGoldenExpectation> BuiltInDemos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DOOM.WAD:DEMO1"] = new(1710, 0, 0, 1, 5, 1710, -2061659, 5450445, 0, 1723913247u, 0, 18, 148),
        ["DOOM.WAD:DEMO2"] = new(2347, 0, 0, 2, 2, 2347, 70814046, 133290953, 0, 466005600u, 0, 18, 146),
        ["DOOM.WAD:DEMO3"] = new(3863, 0, 0, 3, 5, 3863, 62548762, 21122819, 0, 3726333664u, 0, 7, 124),
        ["DOOM.WAD:DEMO4"] = new(818, 0, 0, 4, 2, 818, -16748816, 48093372, -8388608, 3273193568u, 0, 10, 85),
        ["DOOM2.WAD:DEMO1"] = new(1205, 0, 0, 1, 11, 1205, 63752097, 66879015, 8388608, 367740704u, 0, 8, 232),
        ["DOOM2.WAD:DEMO2"] = new(2001, 0, 0, 1, 5, 2001, 42580418, -20036778, 6291456, 3466761216u, 0, 19, 237),
        ["DOOM2.WAD:DEMO3"] = new(4471, 0, 0, 1, 26, 4471, -43365476, -8655350, -16777216, 3701473344u, 0, 35, 175),
        ["PLUTONIA.WAD:DEMO1"] = new(7403, 0, 0, 1, 17, 7403, 21991037, -30426578, 8388608, 2750616671u, 0, 63, 151),
        ["PLUTONIA.WAD:DEMO2"] = new(3483, 0, 0, 1, 10, 3483, -58213516, -2623944, 0, 1174146416u, 0, 15, 219),
        ["PLUTONIA.WAD:DEMO3"] = new(5662, 0, 0, 1, 12, 5662, -36700137, -107999760, -1638400, 60256192u, 0, 49, 142),
        ["TNT.WAD:DEMO1"] = new(4531, 0, 0, 1, 1, 4531, -20516675, 89382973, -4718592, 501442944u, 0, 34, 162),
        ["TNT.WAD:DEMO2"] = new(3653, 0, 0, 1, 12, 3653, 4079292, -22296192, 0, 1595432480u, 0, 21, 208),
        ["TNT.WAD:DEMO3"] = new(3433, 0, 0, 1, 13, 3433, 160938582, 190442538, 8388608, 2054603311u, 0, 33, 11),
    };

    private static readonly DemoTasSpec[] FullGameSuite =
    [
        new(
            "DOOM II 32-Map All-Levels TAS (14:02)",
            "DOOM2.WAD",
            "30uv1402.lmp",
            "https://dsdarchive.com/files/demos/doom2/26828/lvallx1402.zip",
            new(32341, 32, 1, 1, 30, 1046, 188494943, 78638712, -8388608, 1073741824u, 108, 1, 211)),
        new(
            "DOOM II 30-Map Speed TAS (9:42)",
            "DOOM2.WAD",
            "30uvx942.lmp",
            "https://dsdarchive.com/files/demos/doom2/61716/30uvx942.zip",
            new(22819, 30, 1, 1, 30, 750, 174528978, -4079531, 16777216, 989855744u, 130, 1, 54)),
        new(
            "Ultimate DOOM Episode 1 TAS (3:08)",
            "DOOM.WAD",
            "ep1x308.lmp",
            "https://dsdarchive.com/files/demos/doom/53403/ep1x308.zip",
            new(9272, 8, 2, 1, 8, 393, 140496621, 412788809, -8912896, 4110417920u, 9, 9, 221)),
        new(
            "Ultimate DOOM Episode 2 TAS (2:28)",
            "DOOM.WAD",
            "ep2x228.lmp",
            "https://dsdarchive.com/files/demos/doom/58588/ep2x228.zip",
            new(7721, 8, 2, 2, 8, 893, -80044325, 39724970, 1572864, 1140850688u, 0, 1, 155)),
        new(
            "Ultimate DOOM Episode 3 TAS (2:55)",
            "DOOM.WAD",
            "e3dq-255.lmp",
            "https://dsdarchive.com/files/demos/doom/43820/ep3x255.zip",
            new(9605, 8, 2, 3, 8, 275, 91145169, -44051885, 0, 4261412864u, 5, 1, 61)),
        new(
            "Ultimate DOOM Episode 4 TAS (2:15)",
            "DOOM.WAD",
            "e4dq-215.lmp",
            "https://dsdarchive.com/files/demos/doom/43906/ep4x215.zip",
            new(8276, 8, 2, 4, 8, 970, -155660358, -1993186, 3604480, 3372220416u, 23, 36, 76)),
    ];

    /// <summary>Gets the full-game DSDA TAS verification catalog.</summary>
    public static IReadOnlyList<DemoTasSpec> TasSuite => FullGameSuite;

    /// <summary>Looks up the vanilla DOOM v1.9 golden end-state for a built-in IWAD demo lump.</summary>
    public static bool TryGetBuiltIn(string iwadFileName, string demoLump, out DemoGoldenExpectation expected) =>
        BuiltInDemos.TryGetValue($"{iwadFileName}:{demoLump}", out expected);
}

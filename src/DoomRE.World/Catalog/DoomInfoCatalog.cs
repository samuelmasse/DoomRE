namespace DoomRE;

/// <summary>Immutable catalog of DOOM sprites, states, mobj archetypes, weapons, sounds, and music lumps.</summary>
public static class DoomInfoCatalog
{
    public const int WeaponCount = 9;
    public const int AmmoTypeCount = 4;
    public const int CardCount = 6;
    public const int PowerCount = 6;

    private static readonly string[] SpriteNamesData;
    private static readonly DoomStateDef[] StatesData;
    private static readonly DoomMobjInfo[] MobjInfoData;
    private static readonly Dictionary<int, DoomMobjType> DoomEdNumToType;
    private static readonly DoomSfxInfo[] SfxData;
    private static readonly string[] MusicNamesData;
    private static readonly DoomWeaponInfo[] WeaponsData =
    [
        new(
            DoomAmmoType.NoAmmo, DoomStateId.S_PUNCHUP, DoomStateId.S_PUNCHDOWN,
            DoomStateId.S_PUNCH, DoomStateId.S_PUNCH1, DoomStateId.S_NULL),
        new(
            DoomAmmoType.Clip, DoomStateId.S_PISTOLUP, DoomStateId.S_PISTOLDOWN,
            DoomStateId.S_PISTOL, DoomStateId.S_PISTOL1, DoomStateId.S_PISTOLFLASH),
        new(
            DoomAmmoType.Shell, DoomStateId.S_SGUNUP, DoomStateId.S_SGUNDOWN,
            DoomStateId.S_SGUN, DoomStateId.S_SGUN1, DoomStateId.S_SGUNFLASH1),
        new(
            DoomAmmoType.Clip, DoomStateId.S_CHAINUP, DoomStateId.S_CHAINDOWN,
            DoomStateId.S_CHAIN, DoomStateId.S_CHAIN1, DoomStateId.S_CHAINFLASH1),
        new(
            DoomAmmoType.Missile, DoomStateId.S_MISSILEUP, DoomStateId.S_MISSILEDOWN,
            DoomStateId.S_MISSILE, DoomStateId.S_MISSILE1, DoomStateId.S_MISSILEFLASH1),
        new(
            DoomAmmoType.Cell, DoomStateId.S_PLASMAUP, DoomStateId.S_PLASMADOWN,
            DoomStateId.S_PLASMA, DoomStateId.S_PLASMA1, DoomStateId.S_PLASMAFLASH1),
        new(
            DoomAmmoType.Cell, DoomStateId.S_BFGUP, DoomStateId.S_BFGDOWN,
            DoomStateId.S_BFG, DoomStateId.S_BFG1, DoomStateId.S_BFGFLASH1),
        new(
            DoomAmmoType.NoAmmo, DoomStateId.S_SAWUP, DoomStateId.S_SAWDOWN,
            DoomStateId.S_SAW, DoomStateId.S_SAW1, DoomStateId.S_NULL),
        new(
            DoomAmmoType.Shell, DoomStateId.S_DSGUNUP, DoomStateId.S_DSGUNDOWN,
            DoomStateId.S_DSGUN, DoomStateId.S_DSGUN1, DoomStateId.S_DSGUNFLASH1),
    ];

    /// <summary>Gets all 138 4-character sprite prefix names.</summary>
    public static ReadOnlySpan<string> SpriteNames => SpriteNamesData;
    /// <summary>Gets all 967 state table definitions.</summary>
    public static ReadOnlySpan<DoomStateDef> States => StatesData;
    /// <summary>Gets all 137 map object archetype definitions.</summary>
    public static ReadOnlySpan<DoomMobjInfo> MobjInfos => MobjInfoData;
    /// <summary>Gets all 9 weapon definitions.</summary>
    public static ReadOnlySpan<DoomWeaponInfo> Weapons => WeaponsData;
    /// <summary>Gets all 109 sound effect descriptors.</summary>
    public static ReadOnlySpan<DoomSfxInfo> Sfx => SfxData;
    /// <summary>Gets all 68 music lump stems (without <c>D_</c> prefix).</summary>
    public static ReadOnlySpan<string> MusicNames => MusicNamesData;

    static DoomInfoCatalog()
    {
        SpriteNamesData = LoadLines("Data/DoomSprites.txt");
        StatesData = LoadStates();
        MobjInfoData = LoadMobjInfos();
        DoomEdNumToType = [];

        for (var i = 0; i < MobjInfoData.Length; i++)
        {
            var ed = MobjInfoData[i].DoomEdNum;

            if (ed > 0)
                DoomEdNumToType[ed] = (DoomMobjType)i;
        }

        SfxData = LoadSfx();
        MusicNamesData = LoadLines("Data/DoomMusic.txt");
    }

    /// <summary>Gets the state definition for <paramref name="id"/>.</summary>
    public static DoomStateDef GetState(DoomStateId id) => StatesData[(int)id];

    /// <summary>Gets the archetype definition for <paramref name="type"/>.</summary>
    public static DoomMobjInfo GetMobjInfo(DoomMobjType type) => MobjInfoData[(int)type];

    /// <summary>Gets the 4-character sprite prefix for <paramref name="sprite"/>.</summary>
    public static string GetSpriteName(DoomSpriteId sprite) => SpriteNamesData[(int)sprite];

    /// <summary>Gets the weapon descriptor for <paramref name="weapon"/>.</summary>
    public static DoomWeaponInfo GetWeapon(DoomWeaponType weapon) => WeaponsData[(int)weapon];

    /// <summary>Gets the sound effect descriptor for <paramref name="sfx"/>.</summary>
    public static DoomSfxInfo GetSfx(DoomSfxId sfx) =>
        (uint)sfx < (uint)SfxData.Length ? SfxData[(int)sfx] : default;

    /// <summary>Gets the music lump stem (without <c>D_</c>) for <paramref name="music"/>.</summary>
    public static string GetMusicName(DoomMusicId music) =>
        (uint)music < (uint)MusicNamesData.Length ? MusicNamesData[(int)music] : string.Empty;

    /// <summary>Looks up a <see cref="DoomMobjType"/> by its WAD THINGS <c>doomednum</c>.</summary>
    public static bool TryFindByDoomEdNum(int doomEdNum, out DoomMobjType type) =>
        DoomEdNumToType.TryGetValue(doomEdNum, out type);

    private static DoomStateDef[] LoadStates()
    {
        var lines = LoadLines("Data/DoomStates.tsv");
        var result = new DoomStateDef[lines.Length];

        for (var i = 0; i < lines.Length; i++)
        {
            var p = lines[i].Split('\t');
            result[i] = new(
                (DoomSpriteId)int.Parse(p[1]),
                int.Parse(p[2]),
                int.Parse(p[3]),
                (DoomActionId)int.Parse(p[4]),
                (DoomStateId)int.Parse(p[5]),
                int.Parse(p[6]),
                int.Parse(p[7]));
        }

        return result;
    }

    private static DoomMobjInfo[] LoadMobjInfos()
    {
        var lines = LoadLines("Data/DoomMobjInfo.tsv");
        var result = new DoomMobjInfo[lines.Length];

        for (var i = 0; i < lines.Length; i++)
        {
            var p = lines[i].Split('\t');
            result[i] = new(
                int.Parse(p[1]),
                (DoomStateId)int.Parse(p[2]),
                int.Parse(p[3]),
                (DoomStateId)int.Parse(p[4]),
                (DoomSfxId)int.Parse(p[5]),
                int.Parse(p[6]),
                (DoomSfxId)int.Parse(p[7]),
                (DoomStateId)int.Parse(p[8]),
                int.Parse(p[9]),
                (DoomSfxId)int.Parse(p[10]),
                (DoomStateId)int.Parse(p[11]),
                (DoomStateId)int.Parse(p[12]),
                (DoomStateId)int.Parse(p[13]),
                (DoomStateId)int.Parse(p[14]),
                (DoomSfxId)int.Parse(p[15]),
                int.Parse(p[16]),
                int.Parse(p[17]),
                int.Parse(p[18]),
                int.Parse(p[19]),
                int.Parse(p[20]),
                (DoomSfxId)int.Parse(p[21]),
                (DoomMobjFlags)uint.Parse(p[22]),
                (DoomStateId)int.Parse(p[23]));
        }

        return result;
    }

    private static DoomSfxInfo[] LoadSfx()
    {
        var lines = LoadLines("Data/DoomSfx.tsv");
        var result = new DoomSfxInfo[lines.Length];

        for (var i = 0; i < lines.Length; i++)
        {
            var p = lines[i].Split('\t');
            result[i] = new(
                (DoomSfxId)int.Parse(p[0]),
                p[1],
                p[2] == "1",
                int.Parse(p[3]),
                int.Parse(p[4]),
                int.Parse(p[5]),
                int.Parse(p[6]));
        }

        return result;
    }

    private static string[] LoadLines(string resourceName)
    {
        using var stream = typeof(DoomInfoCatalog).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource '{resourceName}'.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var list = new List<string>();

        while (reader.ReadLine() is { } line)
            list.Add(line);

        return [.. list];
    }
}

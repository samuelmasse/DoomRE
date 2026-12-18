namespace DoomRE;

/// <summary>Detected DOOM edition metadata for a loaded <see cref="WadArchive"/>.</summary>
public readonly record struct WadGameIdentity(
    DoomGameMode Mode,
    DoomGameMission Mission,
    string DisplayName,
    int EpisodeCount,
    int MapCount)
{
    /// <summary>Identifies the DOOM mode and mission pack from lump signatures and IWAD filename.</summary>
    public static WadGameIdentity Detect(WadArchive archive)
    {
        if (archive.FindLump("MAP01") >= 0)
            return DetectCommercial(archive);

        if (archive.FindLump("E4M1") >= 0)
            return new(DoomGameMode.Retail, DoomGameMission.Doom, "The Ultimate DOOM", 4, 36);

        if (archive.FindLump("E2M1") >= 0)
            return new(DoomGameMode.Registered, DoomGameMission.Doom, "DOOM Registered", 3, 27);

        if (archive.FindLump("E1M1") >= 0)
            return new(DoomGameMode.Shareware, DoomGameMission.Doom, "DOOM Shareware", 1, 9);

        return new(DoomGameMode.Indetermined, DoomGameMission.None, "Unknown WAD", 0, 0);
    }

    private static WadGameIdentity DetectCommercial(WadArchive archive)
    {
        var iwadName = archive.SourceFileCount > 0
            ? Path.GetFileName(archive.GetSourcePath(0)).ToUpperInvariant()
            : string.Empty;

        if (archive.FindLump("REDTNT2") >= 0 || archive.FindLump("CAVERN5") >= 0 || iwadName == "TNT.WAD")
            return new(DoomGameMode.Commercial, DoomGameMission.Tnt, "Final DOOM: TNT Evilution", 1, 32);

        if (archive.FindLump("CAMO1") >= 0 || archive.FindLump("A-CAMO1") >= 0 || iwadName == "PLUTONIA.WAD")
            return new(DoomGameMode.Commercial, DoomGameMission.Plutonia, "Final DOOM: The Plutonia Experiment", 1, 32);

        return new(DoomGameMode.Commercial, DoomGameMission.Doom2, "DOOM II: Hell on Earth", 1, 32);
    }
}

namespace DoomRE;

/// <summary>Loaded active WAD archive stack and decoded global asset catalogs for <see cref="AppScope"/>.</summary>
[App]
public class AppWadContent
{
    private ContentState state;

    /// <summary>Gets whether an IWAD has been loaded.</summary>
    public bool IsLoaded => state.Archive != null;
    /// <summary>Gets the active WAD archive stack.</summary>
    public WadArchive Archive => state.Archive!;
    /// <summary>Gets the detected DOOM mode and mission pack.</summary>
    public WadGameIdentity Identity => state.Identity;
    /// <summary>Gets the decoded 14-palette PLAYPAL table.</summary>
    public WadPaletteSet Palettes => state.Palettes!;
    /// <summary>Gets the decoded 34-level COLORMAP table.</summary>
    public WadColormap Colormap => state.Colormap!;
    /// <summary>Gets the composited wall textures and flats catalog.</summary>
    public WadTextureCatalog Textures => state.Textures!;
    /// <summary>Gets the decoded sprite frame and rotation catalog.</summary>
    public WadSpriteCatalog Sprites => state.Sprites!;
    /// <summary>Gets the decoded GENMIDI OPL2 instrument bank, if present.</summary>
    public WadGenMidi? GenMidi => state.GenMidi;
    /// <summary>Gets the full path of the loaded IWAD.</summary>
    public string IwadPath => state.IwadPath;
    /// <summary>Gets the diagnostic message recorded when no IWAD could be resolved at startup.</summary>
    public string MissingReason => state.MissingReason ?? string.Empty;

    /// <summary>Records that startup found no usable IWAD and stores <paramref name="reason"/> for the guided setup screen.</summary>
    public void SetMissing(string reason) => state = new() { MissingReason = reason };

    /// <summary>Loads <paramref name="iwadPath"/> and optional <paramref name="pwadPaths"/> into this service.</summary>
    public void Load(string iwadPath, IReadOnlyList<string> pwadPaths)
    {
        var pwads = pwadPaths.Count == 0 ? [] : pwadPaths.ToArray();
        var archive = WadArchive.Load(iwadPath, pwads);
        state = new()
        {
            IwadPath = iwadPath,
            Archive = archive,
            Identity = WadGameIdentity.Detect(archive),
            Palettes = WadPaletteSet.Load(archive),
            Colormap = WadColormap.Load(archive),
            Textures = WadTextureCatalog.Load(archive),
            Sprites = WadSpriteCatalog.Load(archive),
            GenMidi = WadGenMidi.TryLoad(archive),
            MissingReason = string.Empty,
        };
    }

    private struct ContentState
    {
        public string IwadPath;
        public string MissingReason;
        public WadArchive? Archive;
        public WadGameIdentity Identity;
        public WadPaletteSet? Palettes;
        public WadColormap? Colormap;
        public WadTextureCatalog? Textures;
        public WadSpriteCatalog? Sprites;
        public WadGenMidi? GenMidi;
    }
}

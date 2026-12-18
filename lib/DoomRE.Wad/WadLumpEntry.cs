namespace DoomRE;

/// <summary>Metadata for a single lump entry within a loaded <see cref="WadArchive"/> stack.</summary>
public readonly record struct WadLumpEntry(
    int Index,
    string Name,
    int Size,
    int SourceFileIndex,
    bool IsPwad);

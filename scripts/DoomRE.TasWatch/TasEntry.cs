namespace DoomRE;

/// <summary>Catalog entry describing a watchable full-game or custom DOOM <c>.lmp</c> TAS demo.</summary>
public record TasEntry(
    string Title,
    string IwadFileName,
    string FileName,
    string Details,
    string? ArchiveUrl,
    int ExpectedTics,
    int ExpectedRng);

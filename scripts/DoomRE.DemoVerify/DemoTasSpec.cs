namespace DoomRE;

/// <summary>Metadata and vanilla DOOM v1.9 end-state expectation for a full-game DSDA TAS <c>.lmp</c> run.</summary>
public readonly record struct DemoTasSpec(
    string Name,
    string IwadFileName,
    string FileName,
    string ArchiveUrl,
    DemoGoldenExpectation Expected);

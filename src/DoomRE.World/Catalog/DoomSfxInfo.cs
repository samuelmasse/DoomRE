namespace DoomRE;

/// <summary>Static sound effect descriptor (<c>sfxinfo_t</c>) from <c>sounds.c</c>.</summary>
public readonly record struct DoomSfxInfo(
    DoomSfxId Id,
    string Name,
    bool Singularity,
    int Priority,
    int LinkIndex,
    int Pitch,
    int Volume);

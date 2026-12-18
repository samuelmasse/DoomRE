namespace DoomRE;

/// <summary>Music synthesis and soundtrack source preference for <see cref="AppAudio"/>.</summary>
public enum DoomMusicMode
{
    /// <summary>Uses the highest available soundtrack in Modern mode (IDKFA Remix -> SC-55 -> OPL2) and OPL2 in Classic mode.</summary>
    Auto = 0,
    /// <summary>Prefers Andrew Hulshult's IDKFA remastered Ogg Vorbis tracks from <c>extras.wad</c>, falling back to SC-55 then OPL2.</summary>
    Remix = 1,
    /// <summary>Prefers official Roland SC-55 Ogg Vorbis recordings from <c>extras.wad</c>, falling back to OPL2.</summary>
    Midi = 2,
    /// <summary>Always uses the built-in pure-C# OPL2 FM synthesizer.</summary>
    Opl2 = 3,
}

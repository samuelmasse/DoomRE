namespace DoomRE;

/// <summary>Pure semantic output event queues drained by the frontend after each simulation tick.</summary>
[Level]
public class LevelEvents
{
    private readonly List<LevelSoundEvent> sounds = [];
    private DoomMusicId pendingMusic = DoomMusicId.mus_None;
    private bool musicLooping;

    /// <summary>Gets queued sound events emitted during recent simulation ticks.</summary>
    public List<LevelSoundEvent> Sounds => sounds;
    /// <summary>Gets the latest requested music track, or <see cref="DoomMusicId.mus_None"/>.</summary>
    public DoomMusicId PendingMusic => pendingMusic;
    /// <summary>Gets whether the pending music track should loop.</summary>
    public bool MusicLooping => musicLooping;

    /// <summary>Enqueues a spatial sound originating at map object <paramref name="originSlot"/>.</summary>
    public void EmitSound(int originSlot, Vec2i position, DoomSfxId sound)
    {
        if (sound != DoomSfxId.sfx_None)
            sounds.Add(new(originSlot, -1, sound, position, false));
    }

    /// <summary>Enqueues a spatial sound originating at sector <paramref name="sectorIndex"/>.</summary>
    public void EmitSectorSound(int sectorIndex, Vec2i position, DoomSfxId sound)
    {
        if (sound != DoomSfxId.sfx_None)
            sounds.Add(new(-1, sectorIndex, sound, position, false));
    }

    /// <summary>Enqueues a full-volume non-spatial UI or global sound.</summary>
    public void EmitGlobalSound(DoomSfxId sound)
    {
        if (sound != DoomSfxId.sfx_None)
            sounds.Add(new(-1, -1, sound, Vec2i.Zero, true));
    }

    /// <summary>Requests a music track transition.</summary>
    public void RequestMusic(DoomMusicId music, bool looping)
    {
        pendingMusic = music;
        musicLooping = looping;
    }

    /// <summary>Clears the pending music request after the frontend consumes it.</summary>
    public void ClearMusicRequest() => pendingMusic = DoomMusicId.mus_None;
}

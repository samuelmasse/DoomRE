namespace DoomRE;

/// <summary>Semantic sound emission queued by pure simulation for frontend audio playback.</summary>
public readonly record struct LevelSoundEvent(int OriginSlot, int SectorIndex, DoomSfxId SoundId, Vec2i Position, bool IsGlobal);

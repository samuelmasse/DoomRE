namespace DoomRE;

/// <summary>Sound propagation, active special thinker link, and sound origin for a map sector.</summary>
public struct LevelSectorAudio
{
    public int SoundTraversed;
    public int SoundTargetSlot;
    public Vec3i SoundOrigin;
    public Box2i BlockBox;
    public int SpecialThinkerSlot;
}

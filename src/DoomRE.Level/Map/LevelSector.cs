namespace DoomRE;

/// <summary>Mutable runtime sector (<c>sector_t</c>) inside <see cref="LevelMap"/>.</summary>
public class LevelSector(int index, LevelSectorMetrics metrics, LevelSectorAudio audio, int[] lineIndices)
{
    private readonly List<int> thingSlots = [];
    private LevelSectorMetrics metrics = metrics;
    private LevelSectorAudio audio = audio;

    /// <summary>Gets the sector index in <see cref="LevelMap"/>.</summary>
    public int Index => index;
    /// <summary>Gets linedef indices bordering this sector.</summary>
    public ReadOnlySpan<int> Lines => lineIndices;
    /// <summary>Gets active map object slots currently linked into this sector.</summary>
    public List<int> ThingSlots => thingSlots;
    /// <summary>Gets mutable access to heights, flats, lighting, and tags.</summary>
    public ref LevelSectorMetrics Metrics => ref metrics;
    /// <summary>Gets mutable access to sound propagation and active thinker links.</summary>
    public ref LevelSectorAudio Audio => ref audio;
}

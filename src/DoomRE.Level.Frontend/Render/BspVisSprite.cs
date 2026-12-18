namespace DoomRE;

/// <summary>Projected visible sprite awaiting depth-sorted clipped drawing (<c>vissprite_t</c>).</summary>
public struct BspVisSprite
{
    public BspVisSpriteSpan Span;
    public Vec3i WorldPos;
    public int TopZ;
    public DoomMobjFlags Flags;
}

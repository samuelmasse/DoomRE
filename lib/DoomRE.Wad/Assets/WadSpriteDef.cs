namespace DoomRE;

/// <summary>Complete sprite definition (<c>spritedef_t</c>) for a 4-character prefix.</summary>
public class WadSpriteDef(string prefix, WadSpriteFrame[] frames)
{
    /// <summary>Gets the 4-character uppercase sprite prefix (for example <c>TROO</c>).</summary>
    public string Prefix => prefix;
    /// <summary>Gets the number of frames available for this sprite.</summary>
    public int FrameCount => frames.Length;

    /// <summary>Gets frame <paramref name="frameIndex"/> (0 = 'A', 1 = 'B', ...).</summary>
    public WadSpriteFrame GetFrame(int frameIndex) => frames[frameIndex];
}

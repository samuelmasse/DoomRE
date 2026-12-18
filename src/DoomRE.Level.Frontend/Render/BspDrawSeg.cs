namespace DoomRE;

/// <summary>Recorded visible wall segment used for sprite and masked-midtexture clipping (<c>drawseg_t</c>).</summary>
public struct BspDrawSeg
{
    public const int SilNone = 0;
    public const int SilBottom = 1;
    public const int SilTop = 2;
    public const int SilBoth = 3;

    public int SegIndex;
    public int X1;
    public int X2;
    public int Scale1;
    public int Scale2;
    public int ScaleStep;
    public BspDrawSegClips Clips;
}

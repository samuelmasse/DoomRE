namespace DoomRE;

/// <summary>Silhouette heights and opening-buffer offsets recorded for one drawseg.</summary>
public struct BspDrawSegClips
{
    public int Silhouette;
    public int BottomSilHeight;
    public int TopSilHeight;
    public int TopClipOffset;
    public int BottomClipOffset;
    public int MaskedColOffset;
}

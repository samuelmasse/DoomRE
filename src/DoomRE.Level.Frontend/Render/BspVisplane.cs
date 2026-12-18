namespace DoomRE;

/// <summary>Horizontal floor or ceiling span region accumulated during BSP wall traversal (<c>visplane_t</c>).</summary>
public class BspVisplane(int width)
{
    public const ushort Unused = 0xFFFF;

    private readonly ushort[] top = new ushort[width + 2];
    private readonly ushort[] bottom = new ushort[width + 2];
    private PlaneHeader header;

    /// <summary>Gets the padded per-column top row bounds (offset by +1 sentinel).</summary>
    public ushort[] Top => top;
    /// <summary>Gets the padded per-column bottom row bounds (offset by +1 sentinel).</summary>
    public ushort[] Bottom => bottom;
    /// <summary>Gets or sets the plane world Z height in 16.16 fixed-point.</summary>
    public ref int Height => ref header.Height;
    /// <summary>Gets or sets the flat texture index (or sky flat index).</summary>
    public ref int PicNum => ref header.PicNum;
    /// <summary>Gets or sets the sector light level.</summary>
    public ref int LightLevel => ref header.LightLevel;
    /// <summary>Gets or sets the minimum active screen column.</summary>
    public ref int MinX => ref header.MinX;
    /// <summary>Gets or sets the maximum active screen column.</summary>
    public ref int MaxX => ref header.MaxX;

    /// <summary>Resets this pooled visplane for reuse on a new frame.</summary>
    public void Reset(int height, int picNum, int lightLevel, int viewWidth)
    {
        header = new()
        {
            Height = height,
            PicNum = picNum,
            LightLevel = lightLevel,
            MinX = viewWidth,
            MaxX = -1,
        };
        top.AsSpan().Fill(Unused);
        bottom.AsSpan().Clear();
    }

    private struct PlaneHeader
    {
        public int Height;
        public int PicNum;
        public int LightLevel;
        public int MinX;
        public int MaxX;
    }
}

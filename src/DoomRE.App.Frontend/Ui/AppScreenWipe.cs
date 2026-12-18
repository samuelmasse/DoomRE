namespace DoomRE;

/// <summary>Authentic DOOM vertical column-melt screen transition (<c>f_wipe.c</c>).</summary>
[App]
public class AppScreenWipe
{
    private const int Width = AppFrameBuffer.DefaultWidth;
    private const int Height = AppFrameBuffer.DefaultHeight;
    private const int ColumnPairs = Width / 2;

    private static readonly byte[] RndTable =
    [
        0,   8, 109, 220, 222, 241, 149, 107,  75, 248, 254, 140,  16,  66,
        74,  21, 211,  47,  80, 242, 154,  27, 205, 128, 161,  89,  77,  36,
        95, 110,  85,  48, 212, 140, 211, 249,  22,  79, 200,  50,  28, 188,
        52, 140, 202, 120,  68, 145,  62,  70, 184, 190,  91, 197, 152, 224,
        149, 104,  25, 178, 252, 182, 202, 182, 141, 197,   4,  81, 181, 242,
        145,  42,  39, 227, 156, 198, 225, 193, 219,  93, 122, 175, 249,   0,
        175, 143,  70, 239,  46, 246, 163,  53, 163, 109, 168, 135,   2, 235,
        25,  92,  20, 145, 138,  77,  69, 166,  78, 176, 173, 212, 166, 113,
        94, 161,  41,  50, 239,  49, 111, 164,  70,  60,   2,  37, 171,  75,
        136, 156,  11,  56,  42, 146, 138, 229,  73, 146,  77,  61,  98, 196,
        135, 106,  63, 197, 195,  86,  96, 203, 113, 101, 170, 247, 181, 113,
        80, 250, 108,   7, 255, 237, 129, 226,  79, 107, 112, 166, 103, 241,
        24, 223, 239, 120, 198,  58,  60,  82, 128,   3, 184,  66, 143, 224,
        145, 224,  81, 206, 163,  45,  63,  90, 168, 114,  59,  33, 159,  95,
        28, 139, 123,  98, 125, 196,  15,  70, 194, 253,  54,  14, 109, 226,
        71,  17, 161,  93, 186,  87, 244, 138,  20,  52, 123, 251,  26,  36,
        17,  46,  52, 231, 232,  76,  31, 221,  84,  37, 216, 165, 212, 106,
        197, 242,  98,  43,  39, 175, 254, 145, 190,  84, 118, 222, 187, 136,
        120, 163, 236, 249,
    ];

    private readonly byte[] startScreen = new byte[Width * Height];
    private readonly byte[] endScreen = new byte[Width * Height];
    private readonly int[] prevColumnY = new int[ColumnPairs];
    private readonly int[] columnY = new int[ColumnPairs];
    private int rngIndex;
    private bool active;

    /// <summary>Gets the number of independent column-drop pairs (160 across 320px).</summary>
    public int ColumnPairCount => ColumnPairs;
    /// <summary>Gets whether a melt wipe transition is currently playing.</summary>
    public bool IsActive => active;

    /// <summary>Captures the current framebuffer as the melting start frame and starts the melt animation.</summary>
    public void Begin(ReadOnlySpan<byte> sourcePixels)
    {
        if (sourcePixels.Length < startScreen.Length)
            return;

        sourcePixels[..startScreen.Length].CopyTo(startScreen);
        columnY[0] = -(NextByte() % 16);

        for (var i = 1; i < ColumnPairs; i++)
        {
            var r = (NextByte() % 3) - 1;
            columnY[i] = Math.Clamp(columnY[i - 1] + r, -15, 0);
        }

        columnY.AsSpan().CopyTo(prevColumnY);
        active = true;
    }

    /// <summary>Starts the melt animation timeline without copying a classic CPU pixel buffer (for modern GPU wipes).</summary>
    public void BeginTimelineOnly()
    {
        columnY[0] = -(NextByte() % 16);

        for (var i = 1; i < ColumnPairs; i++)
        {
            var r = (NextByte() % 3) - 1;
            columnY[i] = Math.Clamp(columnY[i - 1] + r, -15, 0);
        }

        columnY.AsSpan().CopyTo(prevColumnY);
        active = true;
    }

    /// <summary>Fills <paramref name="dest"/> with smoothly interpolated normalized [0..1] column drop fractions.</summary>
    public void FillNormalizedDrops(Span<float> dest, float fraction)
    {
        var t = Math.Clamp(fraction, 0f, 1f);
        var count = Math.Min(dest.Length, ColumnPairs);

        for (var i = 0; i < count; i++)
        {
            var prev = Math.Max(0, prevColumnY[i]);
            var curr = Math.Max(0, columnY[i]);
            var y = prev + (curr - prev) * t;
            dest[i] = Math.Clamp(y / Height, 0f, 1f);
        }
    }

    /// <summary>Cancels any active wipe immediately.</summary>
    public void Cancel() => active = false;

    /// <summary>Advances the melt transition by <paramref name="tics"/> 35 Hz ticks.</summary>
    public void Tick(int tics)
    {
        if (!active || tics <= 0)
            return;

        for (var step = 0; step < tics; step++)
        {
            columnY.AsSpan().CopyTo(prevColumnY);
            var done = true;

            for (var i = 0; i < ColumnPairs; i++)
            {
                var y = columnY[i];

                if (y < 0)
                {
                    columnY[i] = y + 1;
                    done = false;
                }
                else if (y < Height)
                {
                    var dy = y < 16 ? y + 1 : 8;

                    if (y + dy >= Height)
                        dy = Height - y;

                    columnY[i] = y + dy;
                    done = false;
                }
            }

            if (done)
            {
                active = false;
                return;
            }
        }
    }

    /// <summary>Composites the melting start buffer over the newly rendered <paramref name="targetPixels"/> in place.</summary>
    public void CompositeOnto(Span<byte> targetPixels)
    {
        if (!active || targetPixels.Length < endScreen.Length)
            return;

        targetPixels[..endScreen.Length].CopyTo(endScreen);

        for (var pair = 0; pair < ColumnPairs; pair++)
        {
            var drop = Math.Max(0, columnY[pair]);
            var x0 = pair * 2;
            var x1 = x0 + 1;

            for (var y = 0; y < drop; y++)
            {
                var row = y * Width;
                targetPixels[row + x0] = endScreen[row + x0];
                targetPixels[row + x1] = endScreen[row + x1];
            }

            for (var y = drop; y < Height; y++)
            {
                var dstRow = y * Width;
                var srcRow = (y - drop) * Width;
                targetPixels[dstRow + x0] = startScreen[srcRow + x0];
                targetPixels[dstRow + x1] = startScreen[srcRow + x1];
            }
        }
    }

    private int NextByte()
    {
        rngIndex = (rngIndex + 1) & 0xFF;
        return RndTable[rngIndex];
    }
}

namespace DoomRE;

/// <summary>Verbatim DOOM trigonometric lookup tables loaded from embedded <c>Data/DoomTables.bin</c>.</summary>
public static class DoomTables
{
    private const int FineTangentCount = 4096;
    private const int FineSineCount = 10240;
    private const int TanToAngleCount = 2049;

    private static readonly int[] FineTangentData;
    private static readonly int[] FineSineData;
    private static readonly uint[] TanToAngleData;

    /// <summary>Gets the 4096-entry <c>finetangent</c> 16.16 fixed-point table.</summary>
    public static ReadOnlySpan<int> FineTangent => FineTangentData;
    /// <summary>Gets the 10240-entry <c>finesine</c> table (cosine starts at offset 2048).</summary>
    public static ReadOnlySpan<int> FineSine => FineSineData;
    /// <summary>Gets the 2049-entry <c>tantoangle</c> BAM table.</summary>
    public static ReadOnlySpan<uint> TanToAngle => TanToAngleData;

    static DoomTables()
    {
        using var stream = typeof(DoomTables).Assembly.GetManifestResourceStream("Data/DoomTables.bin")
            ?? throw new InvalidOperationException("Missing embedded resource 'Data/DoomTables.bin'.");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);

        FineTangentData = new int[FineTangentCount];
        FineSineData = new int[FineSineCount];
        TanToAngleData = new uint[TanToAngleCount];

        var off = 0;

        for (var i = 0; i < FineTangentCount; i++, off += 4)
            FineTangentData[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(off, 4));

        for (var i = 0; i < FineSineCount; i++, off += 4)
            FineSineData[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(off, 4));

        for (var i = 0; i < TanToAngleCount; i++, off += 4)
            TanToAngleData[i] = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(off, 4));
    }

    /// <summary>Returns <c>finesine[angle >> 19]</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Sin(uint angle) => FineSineData[angle >> BamAngle.AngleToFineShift];

    /// <summary>Returns <c>finecosine[angle >> 19]</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Cos(uint angle) => FineSineData[(angle >> BamAngle.AngleToFineShift) + (BamAngle.FineAngles / 4)];

    /// <summary>Returns <c>finesine[fineAngle]</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FineSin(int fineAngle) => FineSineData[fineAngle];

    /// <summary>Returns <c>finecosine[fineAngle]</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FineCos(int fineAngle) => FineSineData[fineAngle + (BamAngle.FineAngles / 4)];

    /// <summary>Returns <c>finetangent[index]</c> for index 0..4095.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FineTan(int index) => FineTangentData[index];

    /// <summary>DOOM's <c>SlopeDiv</c> slope-to-table-index helper.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int SlopeDiv(uint num, uint den)
    {
        if (den < 512u)
            return BamAngle.SlopeRange;

        var ans = (num << 3) / (den >> 8);
        return ans <= (uint)BamAngle.SlopeRange ? (int)ans : BamAngle.SlopeRange;
    }

    /// <summary>Computes the 32-bit BAM angle from origin to <paramref name="delta"/> matching <c>R_PointToAngle2</c>.</summary>
    public static uint PointToAngle(Vec2i delta)
    {
        var x = delta.X;
        var y = delta.Y;

        if (x == 0 && y == 0)
            return 0u;

        if (x >= 0)
        {
            if (y >= 0)
                return x > y
                    ? TanToAngleData[SlopeDiv((uint)y, (uint)x)]
                    : BamAngle.Ang90 - 1u - TanToAngleData[SlopeDiv((uint)x, (uint)y)];

            var ay = -y;
            return x > ay
                ? 0u - TanToAngleData[SlopeDiv((uint)ay, (uint)x)]
                : BamAngle.Ang270 + TanToAngleData[SlopeDiv((uint)x, (uint)ay)];
        }

        var ax = -x;

        if (y >= 0)
            return ax > y
                ? BamAngle.Ang180 - 1u - TanToAngleData[SlopeDiv((uint)y, (uint)ax)]
                : BamAngle.Ang90 + TanToAngleData[SlopeDiv((uint)ax, (uint)y)];

        var negY = -y;
        return ax > negY
            ? BamAngle.Ang180 + TanToAngleData[SlopeDiv((uint)negY, (uint)ax)]
            : BamAngle.Ang270 - 1u - TanToAngleData[SlopeDiv((uint)ax, (uint)negY)];
    }
}

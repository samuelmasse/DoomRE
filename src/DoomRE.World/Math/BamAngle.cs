namespace DoomRE;

/// <summary>DOOM 32-bit Binary Angle Measurement (BAM) constants and conversions.</summary>
public static class BamAngle
{
    public const uint Ang45 = 0x20000000u;
    public const uint Ang90 = 0x40000000u;
    public const uint Ang180 = 0x80000000u;
    public const uint Ang270 = 0xC0000000u;
    public const int FineAngles = 8192;
    public const int FineMask = FineAngles - 1;
    public const int AngleToFineShift = 19;
    public const int SlopeRange = 2048;
    public const int SlopeBits = 11;
    public const int DBits = Fixed16.FracBits - SlopeBits;

    /// <summary>Converts an integer degree angle (as stored in THINGS) to 32-bit BAM.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint FromDegrees(int degrees) => (uint)(degrees / 45) * Ang45;

    /// <summary>Converts a 32-bit BAM angle to a fine-angle index in 0..8191.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ToFine(uint angle) => (int)(angle >> AngleToFineShift);

    /// <summary>Returns the two's-complement negated 32-bit BAM angle (<c>0u - angle</c>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Negate(uint angle) => 0u - angle;
}

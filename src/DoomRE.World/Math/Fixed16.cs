namespace DoomRE;

/// <summary>DOOM 16.16 fixed-point arithmetic operations matching <c>m_fixed.c</c>.</summary>
public static class Fixed16
{
    public const int FracBits = 16;
    public const int FracUnit = 1 << FracBits;
    public const int MinValue = int.MinValue;
    public const int MaxValue = int.MaxValue;

    /// <summary>Converts an integer map-unit value to 16.16 fixed-point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int FromInt(int value) => value << FracBits;

    /// <summary>Truncates a 16.16 fixed-point value to an integer (arithmetic right shift).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ToInt(int fixedValue) => fixedValue >> FracBits;

    /// <summary>Converts a 2D map-unit vector to 16.16 fixed-point coordinates.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vec2i FromMapVec(Vec2i mapUnits) => (mapUnits.X << FracBits, mapUnits.Y << FracBits);

    /// <summary>Multiplies two 16.16 fixed-point numbers matching <c>FixedMul</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Mul(int a, int b) => (int)(((long)a * b) >> FracBits);

    /// <summary>Divides two 16.16 fixed-point numbers with DOOM saturation matching <c>FixedDiv</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Div(int a, int b)
    {
        var absA = a == int.MinValue ? int.MaxValue : Math.Abs(a);
        var absB = b == int.MinValue ? int.MaxValue : Math.Abs(b);

        if ((absA >> 14) >= absB)
            return (a ^ b) < 0 ? MinValue : MaxValue;

        var c = ((double)a / b) * FracUnit;

        if (c >= 2147483648.0 || c < -2147483648.0)
            return (a ^ b) < 0 ? MinValue : MaxValue;

        return (int)c;
    }

    /// <summary>DOOM's octagonal approximate 2D distance (<c>P_AproxDistance</c>).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ApproxDistance(Vec2i delta)
    {
        var dx = delta.X == int.MinValue ? int.MaxValue : Math.Abs(delta.X);
        var dy = delta.Y == int.MinValue ? int.MaxValue : Math.Abs(delta.Y);
        return dx < dy ? dx + dy - (dx >> 1) : dx + dy - (dy >> 1);
    }

    /// <summary>Returns 0 if <paramref name="point"/> is on the front (right) side of a directed line, or 1 if back.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int PointOnSide(Vec2i point, Vec2i origin, Vec2i delta)
    {
        if (delta.X == 0)
            return point.X <= origin.X ? (delta.Y > 0 ? 1 : 0) : (delta.Y < 0 ? 1 : 0);

        if (delta.Y == 0)
            return point.Y <= origin.Y ? (delta.X < 0 ? 1 : 0) : (delta.X > 0 ? 1 : 0);

        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;

        if (((delta.Y ^ delta.X ^ dx ^ dy) & int.MinValue) != 0)
            return ((delta.Y ^ dx) & int.MinValue) != 0 ? 1 : 0;

        var left = Mul(delta.Y >> FracBits, dx);
        var right = Mul(dy, delta.X >> FracBits);
        return right < left ? 0 : 1;
    }

    /// <summary>Exact 64-bit cross-product side test used by <c>P_PointOnDivlineSide</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int PointOnDivlineSide(Vec2i point, Vec2i origin, Vec2i delta)
    {
        if (delta.X == 0)
            return point.X <= origin.X ? (delta.Y > 0 ? 1 : 0) : (delta.Y < 0 ? 1 : 0);

        if (delta.Y == 0)
            return point.Y <= origin.Y ? (delta.X < 0 ? 1 : 0) : (delta.X > 0 ? 1 : 0);

        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;

        if (((delta.Y ^ delta.X ^ dx ^ dy) & int.MinValue) != 0)
            return ((delta.Y ^ dx) & int.MinValue) != 0 ? 1 : 0;

        var left = Mul(delta.Y >> 8, dx >> 8);
        var right = Mul(dy >> 8, delta.X >> 8);
        return right < left ? 0 : 1;
    }
}

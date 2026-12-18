namespace DoomRE;

/// <summary>Composited DOOM wall texture stored column-major with an explicit opacity mask.</summary>
public class WadTexture(string name, Vec2i size, byte[] pixels, byte[] opaqueMask, WadPatchPost[][] maskedColumns)
{
    private readonly int widthMask = BitOperations.IsPow2(size.X) ? size.X - 1 : -1;

    /// <summary>Gets the uppercase texture name.</summary>
    public string Name => name;
    /// <summary>Gets the texture dimensions in pixels.</summary>
    public Vec2i Size => size;
    /// <summary>Gets the width in pixels.</summary>
    public int Width => size.X;
    /// <summary>Gets the height in pixels.</summary>
    public int Height => size.Y;
    /// <summary>Gets the horizontal wrap bitmask when width is a power of two, or -1 otherwise.</summary>
    public int WidthMask => widthMask;

    /// <summary>Returns the <see cref="Height"/>-byte column buffer for <paramref name="column"/>.</summary>
    public ReadOnlySpan<byte> GetColumnPixels(int column)
    {
        var x = WrapX(column);
        return pixels.AsSpan(x * size.Y, size.Y);
    }

    /// <summary>Returns the <see cref="Height"/>-byte opacity mask (1 = opaque, 0 = transparent) for <paramref name="column"/>.</summary>
    public ReadOnlySpan<byte> GetColumnMask(int column)
    {
        var x = WrapX(column);
        return opaqueMask.AsSpan(x * size.Y, size.Y);
    }

    /// <summary>Returns pre-built vertical opaque posts for masked midtexture drawing of <paramref name="column"/>.</summary>
    public ReadOnlySpan<WadPatchPost> GetMaskedColumn(int column) => maskedColumns[WrapX(column)];

    private int WrapX(int column)
    {
        if (WidthMask >= 0)
            return column & WidthMask;

        var m = column % size.X;
        return m < 0 ? m + size.X : m;
    }
}

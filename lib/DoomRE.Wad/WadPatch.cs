namespace DoomRE;

/// <summary>Decoded DOOM picture patch (<c>patch_t</c>) used for sprites, HUD graphics, and wall patches.</summary>
public class WadPatch
{
    private readonly Vec2i size;
    private readonly Vec2i offset;
    private readonly WadPatchPost[][] columns;

    /// <summary>Gets the patch dimensions in pixels.</summary>
    public Vec2i Size => size;
    /// <summary>Gets the patch draw origin offset (<c>leftoffset</c>, <c>topoffset</c>).</summary>
    public Vec2i Offset => offset;
    /// <summary>Gets the patch width in pixels.</summary>
    public int Width => size.X;
    /// <summary>Gets the patch height in pixels.</summary>
    public int Height => size.Y;

    private WadPatch(Vec2i size, Vec2i offset, WadPatchPost[][] columns)
    {
        this.size = size;
        this.offset = offset;
        this.columns = columns;
    }

    /// <summary>Gets all vertical posts for column <paramref name="x"/>.</summary>
    public ReadOnlySpan<WadPatchPost> GetColumn(int x) => columns[x];

    /// <summary>Decodes a DOOM column-post patch from raw lump bytes.</summary>
    public static WadPatch Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
            throw new InvalidDataException($"Patch lump too short ({data.Length} bytes).");

        var width = BinaryPrimitives.ReadInt16LittleEndian(data[0..2]);
        var height = BinaryPrimitives.ReadInt16LittleEndian(data[2..4]);
        var leftOffset = BinaryPrimitives.ReadInt16LittleEndian(data[4..6]);
        var topOffset = BinaryPrimitives.ReadInt16LittleEndian(data[6..8]);

        if (width < 0 || height < 0 || 8 + width * 4 > data.Length)
            throw new InvalidDataException($"Invalid patch header ({width}x{height}) in {data.Length}-byte lump.");

        var cols = new WadPatchPost[width][];
        var postScratch = new List<WadPatchPost>(4);

        for (var x = 0; x < width; x++)
        {
            var colOfs = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(8 + x * 4, 4));
            cols[x] = ParseColumn(data, colOfs, postScratch);
        }

        return new((width, height), (leftOffset, topOffset), cols);
    }

    private static WadPatchPost[] ParseColumn(ReadOnlySpan<byte> data, int offset, List<WadPatchPost> scratch)
    {
        scratch.Clear();

        if (offset < 0 || offset >= data.Length)
            return [];

        var pos = offset;
        var currentTop = -1;

        while (pos < data.Length)
        {
            var topDelta = data[pos];

            if (topDelta == 0xFF)
                break;

            if (pos + 3 >= data.Length)
                break;

            var length = data[pos + 1];
            var pixelStart = pos + 3;

            if (pixelStart + length > data.Length)
                break;

            // Tall-patch (DeePsea) support: non-increasing topdelta is relative.
            currentTop = topDelta <= currentTop ? currentTop + topDelta : topDelta;
            scratch.Add(new(currentTop, data.Slice(pixelStart, length).ToArray()));
            pos = pixelStart + length + 1;
        }

        return [.. scratch];
    }
}

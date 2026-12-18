namespace DoomRE;

/// <summary>Decoded BLOCKMAP 128x128 collision grid storing linedef indices per cell.</summary>
public class WadBlockmap(Vec2i origin, Vec2i gridSize, int[][] cellLines)
{
    public const int BlockUnits = 128;

    /// <summary>Gets the blockmap world origin in map units.</summary>
    public Vec2i Origin => origin;
    /// <summary>Gets the blockmap column and row counts.</summary>
    public Vec2i GridSize => gridSize;
    /// <summary>Gets the total number of blockmap cells.</summary>
    public int CellCount => cellLines.Length;

    /// <summary>Gets the linedef indices overlapping cell (<paramref name="bx"/>, <paramref name="by"/>).</summary>
    public ReadOnlySpan<int> GetCellLines(int bx, int by) => cellLines[by * gridSize.X + bx];

    /// <summary>Decodes a BLOCKMAP lump using unsigned 16-bit offsets to support large maps cleanly.</summary>
    public static WadBlockmap Parse(ReadOnlySpan<byte> data, int lineCount)
    {
        if (data.Length < 8)
            throw new InvalidDataException($"BLOCKMAP lump too short ({data.Length} bytes).");

        var orgX = BinaryPrimitives.ReadInt16LittleEndian(data[0..2]);
        var orgY = BinaryPrimitives.ReadInt16LittleEndian(data[2..4]);
        var cols = BinaryPrimitives.ReadUInt16LittleEndian(data[4..6]);
        var rows = BinaryPrimitives.ReadUInt16LittleEndian(data[6..8]);
        var count = cols * rows;
        var cells = new int[count][];
        var scratch = new List<int>(16);

        for (var i = 0; i < count; i++)
        {
            var wordOff = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8 + i * 2, 2));
            var byteOff = wordOff * 2;
            scratch.Clear();

            // Vanilla P_BlockLinesIterator does not skip the leading 0x0000; DOOMBSP relies on it to include linedef 0.
            while (byteOff + 2 <= data.Length)
            {
                var lineIdx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(byteOff, 2));

                if (lineIdx == 0xFFFF)
                    break;

                if (lineIdx < lineCount)
                    scratch.Add(lineIdx);

                byteOff += 2;
            }

            cells[i] = [.. scratch];
        }

        return new((orgX, orgY), (cols, rows), cells);
    }
}

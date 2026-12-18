namespace DoomRE;

/// <summary>Complete decoded DOOM map loaded from the ten lumps following a map marker.</summary>
public class WadMapData(
    string name,
    Vec2i[] vertexes,
    WadMapThing[] things,
    WadMapLinedef[] linedefs,
    WadMapSidedef[] sidedefs,
    WadMapSector[] sectors,
    WadMapSeg[] segs,
    WadMapSubsector[] subsectors,
    WadMapNode[] nodes,
    byte[] reject,
    WadBlockmap blockmap)
{
    private const int ThingsOffset = 1;
    private const int LinedefsOffset = 2;
    private const int SidedefsOffset = 3;
    private const int VertexesOffset = 4;
    private const int SegsOffset = 5;
    private const int SubsectorsOffset = 6;
    private const int NodesOffset = 7;
    private const int SectorsOffset = 8;
    private const int RejectOffset = 9;
    private const int BlockmapOffset = 10;

    private readonly MapGeometry geometry = new()
    {
        Vertexes = vertexes,
        Things = things,
        Linedefs = linedefs,
        Sidedefs = sidedefs,
        Sectors = sectors,
        Segs = segs,
        Subsectors = subsectors,
        Nodes = nodes,
        Reject = reject,
        Blockmap = blockmap,
    };

    /// <summary>Gets the map marker lump name (for example <c>E1M1</c> or <c>MAP01</c>).</summary>
    public string Name => name;
    /// <summary>Gets raw map vertices in map units.</summary>
    public ReadOnlySpan<Vec2i> Vertexes => geometry.Vertexes;
    /// <summary>Gets raw map things.</summary>
    public ReadOnlySpan<WadMapThing> Things => geometry.Things;
    /// <summary>Gets raw map linedefs.</summary>
    public ReadOnlySpan<WadMapLinedef> Linedefs => geometry.Linedefs;
    /// <summary>Gets raw map sidedefs.</summary>
    public ReadOnlySpan<WadMapSidedef> Sidedefs => geometry.Sidedefs;
    /// <summary>Gets raw map sectors.</summary>
    public ReadOnlySpan<WadMapSector> Sectors => geometry.Sectors;
    /// <summary>Gets raw map segs.</summary>
    public ReadOnlySpan<WadMapSeg> Segs => geometry.Segs;
    /// <summary>Gets raw map subsectors.</summary>
    public ReadOnlySpan<WadMapSubsector> Subsectors => geometry.Subsectors;
    /// <summary>Gets raw map BSP nodes.</summary>
    public ReadOnlySpan<WadMapNode> Nodes => geometry.Nodes;
    /// <summary>Gets raw REJECT visibility bitmatrix bytes.</summary>
    public ReadOnlySpan<byte> Reject => geometry.Reject;
    /// <summary>Gets the decoded BLOCKMAP grid.</summary>
    public WadBlockmap Blockmap => geometry.Blockmap;

    /// <summary>Loads map <paramref name="mapName"/> from <paramref name="archive"/>.</summary>
    public static WadMapData Load(WadArchive archive, string mapName)
    {
        var marker = archive.GetLump(mapName);

        if (marker + BlockmapOffset >= archive.LumpCount)
            throw new InvalidDataException($"Map '{mapName}' is missing required trailing lumps.");

        var vertexes = ReadVertexes(archive.GetBytes(marker + VertexesOffset));
        var things = ReadThings(archive.GetBytes(marker + ThingsOffset));
        var linedefs = ReadLinedefs(archive.GetBytes(marker + LinedefsOffset));
        var sidedefs = ReadSidedefs(archive.GetBytes(marker + SidedefsOffset));
        var sectors = ReadSectors(archive.GetBytes(marker + SectorsOffset));
        var segs = ReadSegs(archive.GetBytes(marker + SegsOffset));
        var subsectors = ReadSubsectors(archive.GetBytes(marker + SubsectorsOffset));
        var nodes = ReadNodes(archive.GetBytes(marker + NodesOffset));
        var reject = archive.GetBytes(marker + RejectOffset).ToArray();
        var blockmap = WadBlockmap.Parse(archive.GetBytes(marker + BlockmapOffset), linedefs.Length);

        return new(mapName.ToUpperInvariant(), vertexes, things, linedefs, sidedefs, sectors, segs, subsectors, nodes,
            reject, blockmap);
    }

    /// <summary>Enumerates all map marker names present in <paramref name="archive"/>.</summary>
    public static List<string> FindMapNames(WadArchive archive)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i + BlockmapOffset < archive.LumpCount; i++)
        {
            if (!archive.GetEntry(i + ThingsOffset).Name.Equals("THINGS", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!archive.GetEntry(i + LinedefsOffset).Name.Equals("LINEDEFS", StringComparison.OrdinalIgnoreCase))
                continue;

            var name = archive.GetEntry(i).Name;

            if (seen.Add(name))
                names.Add(name);
        }

        return names;
    }

    private static Vec2i[] ReadVertexes(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 4;
        var result = new Vec2i[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 4;
            result[i] = (
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 2, 2)));
        }

        return result;
    }

    private static WadMapThing[] ReadThings(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 10;
        var result = new WadMapThing[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 10;
            var x = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2));
            var y = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 2, 2));
            var angle = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 4, 2));
            var type = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 6, 2));
            var options = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 8, 2));
            result[i] = new((x, y), angle, type, options);
        }

        return result;
    }

    private static WadMapLinedef[] ReadLinedefs(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 14;
        var result = new WadMapLinedef[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 14;
            result[i] = new(
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 2, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 4, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 6, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 8, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 10, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 12, 2)));
        }

        return result;
    }

    private static WadMapSidedef[] ReadSidedefs(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 30;
        var result = new WadMapSidedef[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 30;
            var tx = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2));
            var ty = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 2, 2));
            var top = WadArchive.DecodeLumpName(data.Slice(off + 4, 8));
            var bot = WadArchive.DecodeLumpName(data.Slice(off + 12, 8));
            var mid = WadArchive.DecodeLumpName(data.Slice(off + 20, 8));
            var sec = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 28, 2));
            result[i] = new((tx, ty), top, bot, mid, sec);
        }

        return result;
    }

    private static WadMapSector[] ReadSectors(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 26;
        var result = new WadMapSector[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 26;
            result[i] = new(
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 2, 2)),
                WadArchive.DecodeLumpName(data.Slice(off + 4, 8)),
                WadArchive.DecodeLumpName(data.Slice(off + 12, 8)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 20, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 22, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 24, 2)));
        }

        return result;
    }

    private static WadMapSeg[] ReadSegs(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 12;
        var result = new WadMapSeg[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 12;
            result[i] = new(
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 2, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 4, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 6, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 8, 2)),
                BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 10, 2)));
        }

        return result;
    }

    private static WadMapSubsector[] ReadSubsectors(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 4;
        var result = new WadMapSubsector[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 4;
            result[i] = new(
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off, 2)),
                BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 2, 2)));
        }

        return result;
    }

    private static WadMapNode[] ReadNodes(ReadOnlySpan<byte> data)
    {
        var count = data.Length / 28;
        var result = new WadMapNode[count];

        for (var i = 0; i < count; i++)
        {
            var off = i * 28;
            var x = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2));
            var y = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 2, 2));
            var dx = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 4, 2));
            var dy = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 6, 2));
            var rBox = ReadBBox(data.Slice(off + 8, 8));
            var lBox = ReadBBox(data.Slice(off + 16, 8));
            var rChild = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 24, 2));
            var lChild = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 26, 2));
            result[i] = new((x, y), (dx, dy), rBox, lBox, rChild, lChild);
        }

        return result;
    }

    private static Box2i ReadBBox(ReadOnlySpan<byte> s)
    {
        // WAD bbox order: top (maxY), bottom (minY), left (minX), right (maxX).
        var top = BinaryPrimitives.ReadInt16LittleEndian(s[0..2]);
        var bottom = BinaryPrimitives.ReadInt16LittleEndian(s[2..4]);
        var left = BinaryPrimitives.ReadInt16LittleEndian(s[4..6]);
        var right = BinaryPrimitives.ReadInt16LittleEndian(s[6..8]);
        return new((left, bottom), (right, top));
    }

    private struct MapGeometry
    {
        public Vec2i[] Vertexes;
        public WadMapThing[] Things;
        public WadMapLinedef[] Linedefs;
        public WadMapSidedef[] Sidedefs;
        public WadMapSector[] Sectors;
        public WadMapSeg[] Segs;
        public WadMapSubsector[] Subsectors;
        public WadMapNode[] Nodes;
        public byte[] Reject;
        public WadBlockmap Blockmap;
    }
}

namespace DoomRE;

/// <summary>Complete runtime map geometry, BSP tree, blockmap, REJECT matrix, and animated texture tables.</summary>
[Level]
public class LevelMap(AppWadContent wadContent, AppGameCatalog catalog, LevelDescriptor descriptor)
{
    public const int MapBlockShift = Fixed16.FracBits + 7;

    private MapState state;

    /// <summary>Gets fixed-point map vertices.</summary>
    public Vec2i[] Vertexes => state.Vertexes;
    /// <summary>Gets runtime sectors.</summary>
    public LevelSector[] Sectors => state.Sectors;
    /// <summary>Gets runtime sidedefs.</summary>
    public LevelSidedef[] Sidedefs => state.Sidedefs;
    /// <summary>Gets runtime linedefs.</summary>
    public LevelLinedef[] Linedefs => state.Linedefs;
    /// <summary>Gets runtime segs.</summary>
    public LevelSeg[] Segs => state.Segs;
    /// <summary>Gets runtime subsectors.</summary>
    public LevelSubsector[] Subsectors => state.Subsectors;
    /// <summary>Gets runtime BSP nodes.</summary>
    public LevelNode[] Nodes => state.Nodes;
    /// <summary>Gets decoded blockmap grid.</summary>
    public WadBlockmap Blockmap => state.Blockmap;
    /// <summary>Gets fixed-point blockmap origin.</summary>
    public Vec2i BlockmapOrigin => state.BlockmapOrigin;
    /// <summary>Gets animated wall texture translation array.</summary>
    public int[] TextureTranslation => state.TextureTranslation;
    /// <summary>Gets animated flat translation array.</summary>
    public int[] FlatTranslation => state.FlatTranslation;
    /// <summary>Gets the resolved <c>F_SKY1</c> flat index.</summary>
    public int SkyFlatIndex => state.SkyFlatIndex;
    /// <summary>Gets the resolved episode/map sky wall texture index.</summary>
    public int SkyTextureIndex => state.SkyTextureIndex;
    /// <summary>Gets raw THINGS loaded from the map lump.</summary>
    public WadMapThing[] RawThings => state.RawThings;
    /// <summary>Gets or sets the monotonic line/sector traversal stamp.</summary>
    public ref int ValidCount => ref state.ValidCount;

    /// <summary>Builds all runtime geometry from the WAD map lumps for <see cref="LevelDescriptor"/>.</summary>
    public void Load()
    {
        var raw = WadMapData.Load(wadContent.Archive, descriptor.MapLumpName);
        var textures = wadContent.Textures;

        var verts = BuildVertexes(raw.Vertexes);
        var sides = BuildSidedefs(raw.Sidedefs, textures);
        var lines = BuildLinedefs(raw.Linedefs, verts, sides);
        var sectors = BuildSectors(raw.Sectors, lines, verts, raw.Blockmap, textures);
        var segs = BuildSegs(raw.Segs, lines, sides);
        var subsectors = BuildSubsectors(raw.Subsectors, segs);
        var nodes = BuildNodes(raw.Nodes);

        var texTrans = new int[textures.TextureCount];

        for (var i = 0; i < texTrans.Length; i++)
            texTrans[i] = i;

        var flatTrans = new int[textures.FlatCount];

        for (var i = 0; i < flatTrans.Length; i++)
            flatTrans[i] = i;

        var skyName = catalog.GetSkyTextureName(wadContent.Identity.Mode, descriptor.Episode, descriptor.Map);

        state = new()
        {
            Vertexes = verts,
            Sectors = sectors,
            Sidedefs = sides,
            Linedefs = lines,
            Segs = segs,
            Subsectors = subsectors,
            Nodes = nodes,
            Reject = raw.Reject.ToArray(),
            Blockmap = raw.Blockmap,
            BlockmapOrigin = Fixed16.FromMapVec(raw.Blockmap.Origin),
            TextureTranslation = texTrans,
            FlatTranslation = flatTrans,
            SkyFlatIndex = textures.TryFindFlat("F_SKY1"),
            SkyTextureIndex = textures.FindTexture(skyName),
            RawThings = raw.Things.ToArray(),
            ValidCount = 1,
        };
    }

    /// <summary>Walks the BSP tree to find the subsector containing fixed-point <paramref name="point"/>.</summary>
    public int PointInSubsector(Vec2i point)
    {
        if (state.Nodes.Length == 0)
            return 0;

        var nodeNum = state.Nodes.Length - 1;

        while ((nodeNum & WadMapNode.SubsectorFlag) == 0)
        {
            ref readonly var node = ref state.Nodes[nodeNum];
            var side = Fixed16.PointOnSide(point, node.Origin, node.Delta);
            nodeNum = side == 0 ? node.RightChild : node.LeftChild;
        }

        return nodeNum & ~WadMapNode.SubsectorFlag;
    }

    /// <summary>Checks the REJECT matrix bit for fast sector-to-sector line-of-sight rejection.</summary>
    public bool IsRejected(int sectorA, int sectorB)
    {
        var bit = sectorA * state.Sectors.Length + sectorB;
        var byteIdx = bit >> 3;

        if ((uint)byteIdx >= (uint)state.Reject.Length)
            return false;

        return (state.Reject[byteIdx] & (1 << (bit & 7))) != 0;
    }

    /// <summary>Converts a fixed-point world coordinate to blockmap grid cell coordinates.</summary>
    public Vec2i WorldToBlock(Vec2i pos) => (
        (pos.X - state.BlockmapOrigin.X) >> MapBlockShift,
        (pos.Y - state.BlockmapOrigin.Y) >> MapBlockShift);

    private static Vec2i[] BuildVertexes(ReadOnlySpan<Vec2i> raw)
    {
        var result = new Vec2i[raw.Length];

        for (var i = 0; i < raw.Length; i++)
            result[i] = Fixed16.FromMapVec(raw[i]);

        return result;
    }

    private static LevelSidedef[] BuildSidedefs(ReadOnlySpan<WadMapSidedef> raw, WadTextureCatalog textures)
    {
        var result = new LevelSidedef[raw.Length];

        for (var i = 0; i < raw.Length; i++)
        {
            var s = raw[i];
            result[i] = new()
            {
                TextureOffset = Fixed16.FromMapVec(s.TextureOffset),
                TopTexture = textures.FindTexture(s.TopTexture),
                BottomTexture = textures.FindTexture(s.BottomTexture),
                MidTexture = textures.FindTexture(s.MidTexture),
                SectorIndex = s.Sector,
            };
        }

        return result;
    }

    private static LevelLinedef[] BuildLinedefs(ReadOnlySpan<WadMapLinedef> raw, Vec2i[] verts, LevelSidedef[] sides)
    {
        var result = new LevelLinedef[raw.Length];

        for (var i = 0; i < raw.Length; i++)
        {
            var l = raw[i];
            var p1 = verts[l.V1];
            var p2 = verts[l.V2];
            var delta = p2 - p1;
            var slope = delta.X == 0 ? DoomSlopeType.Vertical
                : delta.Y == 0 ? DoomSlopeType.Horizontal
                : Fixed16.Div(delta.Y, delta.X) > 0 ? DoomSlopeType.Positive
                : DoomSlopeType.Negative;
            var box = new Box2i(
                (Math.Min(p1.X, p2.X), Math.Min(p1.Y, p2.Y)),
                (Math.Max(p1.X, p2.X), Math.Max(p1.Y, p2.Y)));
            var frontSec = l.RightSidedef >= 0 ? sides[l.RightSidedef].SectorIndex : -1;
            var backSec = l.LeftSidedef >= 0 ? sides[l.LeftSidedef].SectorIndex : -1;

            result[i] = new()
            {
                Geo = new() { V1 = l.V1, V2 = l.V2, Delta = delta, BoundingBox = box, SlopeType = slope },
                Sides = new(l.RightSidedef, l.LeftSidedef, frontSec, backSec),
                Flags = (DoomLineFlags)l.Flags,
                Special = l.Special,
                Tag = l.Tag,
            };
        }

        return result;
    }

    private static LevelSector[] BuildSectors(
        ReadOnlySpan<WadMapSector> raw,
        LevelLinedef[] lines,
        Vec2i[] verts,
        WadBlockmap blockmap,
        WadTextureCatalog textures)
    {
        var sectorLines = CollectSectorLines(raw.Length, lines);
        var orgFixed = Fixed16.FromMapVec(blockmap.Origin);
        var result = new LevelSector[raw.Length];

        for (var i = 0; i < raw.Length; i++)
        {
            var s = raw[i];
            var lineIds = sectorLines[i];
            var (soundOrg, blockBox) = ComputeSectorBounds(lineIds, lines, verts, orgFixed, blockmap.GridSize);
            var metrics = new LevelSectorMetrics
            {
                FloorHeight = Fixed16.FromInt(s.FloorHeight),
                CeilingHeight = Fixed16.FromInt(s.CeilingHeight),
                FloorPic = textures.FindFlat(s.FloorFlat),
                CeilingPic = textures.FindFlat(s.CeilingFlat),
                LightLevel = s.LightLevel,
                Special = s.Special,
                Tag = s.Tag,
            };
            var audio = new LevelSectorAudio
            {
                SoundTargetSlot = -1,
                SoundOrigin = soundOrg,
                BlockBox = blockBox,
                SpecialThinkerSlot = -1,
            };
            result[i] = new(i, metrics, audio, [.. lineIds]);
        }

        return result;
    }

    private static List<int>[] CollectSectorLines(int sectorCount, LevelLinedef[] lines)
    {
        var sectorLines = new List<int>[sectorCount];

        for (var i = 0; i < sectorCount; i++)
            sectorLines[i] = [];

        for (var i = 0; i < lines.Length; i++)
        {
            var fs = lines[i].Sides.FrontSector;
            var bs = lines[i].Sides.BackSector;

            if (fs >= 0 && fs < sectorCount)
                sectorLines[fs].Add(i);

            if (bs >= 0 && bs < sectorCount && bs != fs)
                sectorLines[bs].Add(i);
        }

        return sectorLines;
    }

    private static (Vec3i SoundOrigin, Box2i BlockBox) ComputeSectorBounds(
        List<int> lineIds,
        LevelLinedef[] lines,
        Vec2i[] verts,
        Vec2i orgFixed,
        Vec2i gridSize)
    {
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        var maxX = int.MinValue;
        var maxY = int.MinValue;

        foreach (var lineIdx in lineIds)
        {
            var p1 = verts[lines[lineIdx].Geo.V1];
            var p2 = verts[lines[lineIdx].Geo.V2];
            minX = Math.Min(minX, Math.Min(p1.X, p2.X));
            minY = Math.Min(minY, Math.Min(p1.Y, p2.Y));
            maxX = Math.Max(maxX, Math.Max(p1.X, p2.X));
            maxY = Math.Max(maxY, Math.Max(p1.Y, p2.Y));
        }

        if (minX > maxX)
            return (Vec3i.Zero, new(Vec2i.Zero, Vec2i.Zero));

        var midX = (maxX + minX) / 2;
        var midY = (maxY + minY) / 2;
        var maxRadius = Fixed16.FromInt(32);
        var bMinX = Math.Clamp((minX - orgFixed.X - maxRadius) >> MapBlockShift, 0, Math.Max(0, gridSize.X - 1));
        var bMaxX = Math.Clamp((maxX - orgFixed.X + maxRadius) >> MapBlockShift, 0, Math.Max(0, gridSize.X - 1));
        var bMinY = Math.Clamp((minY - orgFixed.Y - maxRadius) >> MapBlockShift, 0, Math.Max(0, gridSize.Y - 1));
        var bMaxY = Math.Clamp((maxY - orgFixed.Y + maxRadius) >> MapBlockShift, 0, Math.Max(0, gridSize.Y - 1));
        return ((midX, midY, 0), new((bMinX, bMinY), (bMaxX, bMaxY)));
    }

    private static LevelSeg[] BuildSegs(ReadOnlySpan<WadMapSeg> raw, LevelLinedef[] lines, LevelSidedef[] sides)
    {
        var result = new LevelSeg[raw.Length];

        for (var i = 0; i < raw.Length; i++)
        {
            var s = raw[i];
            ref readonly var line = ref lines[s.Linedef];
            var sideIdx = s.Side == 0 ? line.Sides.RightSidedef : line.Sides.LeftSidedef;
            var oppSideIdx = s.Side == 0 ? line.Sides.LeftSidedef : line.Sides.RightSidedef;
            var frontSec = sideIdx >= 0 ? sides[sideIdx].SectorIndex : -1;
            var backSec = (line.Flags & DoomLineFlags.TwoSided) != 0 && oppSideIdx >= 0 ? sides[oppSideIdx].SectorIndex : -1;
            result[i] = new(s.V1, s.V2, Fixed16.FromInt(s.Offset), (uint)(s.Angle << 16), sideIdx, s.Linedef, frontSec, backSec);
        }

        return result;
    }

    private static LevelSubsector[] BuildSubsectors(ReadOnlySpan<WadMapSubsector> raw, LevelSeg[] segs)
    {
        var result = new LevelSubsector[raw.Length];

        for (var i = 0; i < raw.Length; i++)
        {
            var ss = raw[i];
            result[i] = new(ss.FirstSeg < segs.Length ? segs[ss.FirstSeg].FrontSector : 0, ss.SegCount, ss.FirstSeg);
        }

        return result;
    }

    private static LevelNode[] BuildNodes(ReadOnlySpan<WadMapNode> raw)
    {
        var result = new LevelNode[raw.Length];

        for (var i = 0; i < raw.Length; i++)
        {
            var n = raw[i];
            var rightBox = new Box2i(Fixed16.FromMapVec(n.RightBox.Min), Fixed16.FromMapVec(n.RightBox.Max));
            var leftBox = new Box2i(Fixed16.FromMapVec(n.LeftBox.Min), Fixed16.FromMapVec(n.LeftBox.Max));
            result[i] = new(Fixed16.FromMapVec(n.Origin), Fixed16.FromMapVec(n.Delta), rightBox, leftBox, n.RightChild, n.LeftChild);
        }

        return result;
    }

    private struct MapState
    {
        public Vec2i[] Vertexes;
        public LevelSector[] Sectors;
        public LevelSidedef[] Sidedefs;
        public LevelLinedef[] Linedefs;
        public LevelSeg[] Segs;
        public LevelSubsector[] Subsectors;
        public LevelNode[] Nodes;
        public byte[] Reject;
        public WadBlockmap Blockmap;
        public Vec2i BlockmapOrigin;
        public int[] TextureTranslation;
        public int[] FlatTranslation;
        public int SkyFlatIndex;
        public int SkyTextureIndex;
        public WadMapThing[] RawThings;
        public int ValidCount;
    }
}

namespace DoomRE;

/// <summary>Maintains sector thing lists and 128x128 blockmap thing links (<c>P_SetThingPosition</c>).</summary>
[Level]
public class LevelThingLinks(LevelMap map)
{
    private List<int>[] blockLinks = [];

    /// <summary>Allocates one thing slot list per blockmap cell after <see cref="LevelMap.Load"/>.</summary>
    public void Initialize()
    {
        var cellCount = Math.Max(1, map.Blockmap.CellCount);
        blockLinks = new List<int>[cellCount];

        for (var i = 0; i < cellCount; i++)
            blockLinks[i] = [];
    }

    /// <summary>Clears all sector and blockmap thing lists (used before restoring a savegame).</summary>
    public void ClearAll()
    {
        foreach (var sec in map.Sectors)
            sec.ThingSlots.Clear();

        for (var i = 0; i < blockLinks.Length; i++)
            blockLinks[i].Clear();
    }

    /// <summary>Gets the thing slot list for blockmap cell (<paramref name="bx"/>, <paramref name="by"/>).</summary>
    public List<int> GetBlockThings(int bx, int by) => blockLinks[by * map.Blockmap.GridSize.X + bx];

    /// <summary>Removes <paramref name="ent"/> from its current sector and blockmap thing lists.</summary>
    public void UnsetThingPosition(EntMutIdx ent)
    {
        var slot = ent.Slot;

        if ((ent.Flags & DoomMobjFlags.NoSector) == 0)
        {
            var sec = ent.Sector;

            if ((uint)sec < (uint)map.Sectors.Length)
                map.Sectors[sec].ThingSlots.Remove(slot);
        }

        if ((ent.Flags & DoomMobjFlags.NoBlockmap) == 0)
        {
            var cell = ent.BlockCell;

            if ((uint)cell < (uint)blockLinks.Length)
                blockLinks[cell].Remove(slot);

            ent.BlockCell = -1;
        }
    }

    /// <summary>Resolves <paramref name="ent"/>'s subsector/sector and links it into sector and blockmap lists.</summary>
    public void SetThingPosition(EntMutIdx ent)
    {
        var pos = ent.Position;
        var ssIdx = map.PointInSubsector((pos.X, pos.Y));
        var secIdx = map.Subsectors[ssIdx].Sector;
        ent.Subsector = ssIdx;
        ent.Sector = secIdx;
        var slot = ent.Slot;

        if ((ent.Flags & DoomMobjFlags.NoSector) == 0)
            map.Sectors[secIdx].ThingSlots.Add(slot);

        if ((ent.Flags & DoomMobjFlags.NoBlockmap) == 0)
        {
            var grid = map.Blockmap.GridSize;
            var block = map.WorldToBlock((pos.X, pos.Y));

            if (block.X >= 0 && block.X < grid.X && block.Y >= 0 && block.Y < grid.Y)
            {
                var cell = block.Y * grid.X + block.X;
                ent.BlockCell = cell;
                blockLinks[cell].Add(slot);
            }
            else ent.BlockCell = -1;
        }
        else ent.BlockCell = -1;
    }
}

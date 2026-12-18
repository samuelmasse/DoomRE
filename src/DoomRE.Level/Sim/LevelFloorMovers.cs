namespace DoomRE;

/// <summary>Floor mover, stair builder, and donut sector thinkers (<c>p_floor.c</c>).</summary>
[Level]
public class LevelFloorMovers(
    AppWadContent wadContent,
    WorldSession session,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelGeomQueries geom,
    LevelPlaneMover planeMover,
    LevelEvents events)
{
    public const int FloorSpeed = Fixed16.FracUnit;

    /// <summary>Moves tagged floors (<c>EV_DoFloor</c>).</summary>
    public bool DoFloor(int lineIndex, int floorType) => DoFloorByTag(map.Linedefs[lineIndex].Tag, lineIndex, floorType);

    /// <summary>Moves floors matching <paramref name="tag"/> without requiring a trigger linedef (used by <c>A_BossDeath</c>).</summary>
    public bool DoFloorByTag(short tag, int floorType) => DoFloorByTag(tag, -1, floorType);

    /// <summary>Builds ascending stairs from tagged starting sectors (<c>EV_BuildStairs</c>).</summary>
    public bool BuildStairs(short tag, bool turbo)
    {
        var speed = turbo ? FloorSpeed * 4 : FloorSpeed / 4;
        var stairSize = turbo ? 16 * Fixed16.FracUnit : 8 * Fixed16.FracUnit;
        var triggered = false;

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag || sec.Audio.SpecialThinkerSlot >= 0)
                continue;

            triggered = true;
            var current = sec;
            var height = current.Metrics.FloorHeight + stairSize;
            var texture = current.Metrics.FloorPic;

            while (true)
            {
                SpawnSimpleFloor(current, 1, speed, height, false);
                var next = FindNextStairSector(current, texture, stairSize, ref height);

                if (next == null)
                    break;

                current = next;
            }
        }

        return triggered;
    }

    /// <summary>Raises pillar and lowers surrounding ring (<c>EV_DoDonut</c>).</summary>
    public bool DoDonut(short tag)
    {
        var triggered = false;

        foreach (var s1 in map.Sectors)
        {
            if (s1.Metrics.Tag != tag || s1.Audio.SpecialThinkerSlot >= 0 || s1.Lines.Length == 0)
                continue;

            var s2 = geom.GetNextSector(s1.Lines[0], s1.Index);

            if (s2 == null)
                continue;

            var s3 = FindDonutOuterSector(s1, s2);

            if (s3 == null)
                continue;

            triggered = true;
            SpawnDonutRing(s1, s2, s3);
        }

        return triggered;
    }

    /// <summary>Ticks one moving floor thinker Ent (<c>T_MoveFloor</c>).</summary>
    public void TickFloor(EntMutIdx ent)
    {
        var d = ent.SectorThinker;
        var aux = ent.SectorAux;
        var sec = map.Sectors[d.SectorIndex];
        var res = planeMover.MovePlane(sec, d.Speed, d.TargetHeight, aux.Crush, 0, d.Direction);

        if ((session.State.Totals.GameTic & 7) == 0)
            events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_stnmov);

        if (res != LevelPlaneResult.PastDest)
            return;

        if (aux.NewFlat >= 0)
            sec.Metrics.FloorPic = aux.NewFlat;

        if (aux.NewSpecial >= 0)
            sec.Metrics.Special = aux.NewSpecial;

        events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_pstop);
        sec.Audio.SpecialThinkerSlot = -1;
        thinkers.MarkRemoved(ent.Slot);
    }

    private bool DoFloorByTag(short tag, int lineIndex, int floorType)
    {
        var triggered = false;

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag || sec.Audio.SpecialThinkerSlot >= 0)
                continue;

            triggered = true;
            SpawnFloorThinker(sec, lineIndex, floorType);
        }

        return triggered;
    }

    private LevelSector? FindNextStairSector(LevelSector current, int texture, int stairSize, ref int height)
    {
        foreach (var lineIdx in current.Lines)
        {
            ref readonly var l = ref map.Linedefs[lineIdx];

            if ((l.Flags & DoomLineFlags.TwoSided) == 0 || l.Sides.FrontSector != current.Index || l.Sides.BackSector < 0)
                continue;

            var candidate = map.Sectors[l.Sides.BackSector];

            if (candidate.Metrics.FloorPic != texture)
                continue;

            height += stairSize;

            if (candidate.Audio.SpecialThinkerSlot < 0)
                return candidate;
        }

        return null;
    }

    private LevelSector? FindDonutOuterSector(LevelSector s1, LevelSector s2)
    {
        foreach (var lineIdx in s2.Lines)
        {
            ref readonly var l = ref map.Linedefs[lineIdx];

            if ((l.Flags & DoomLineFlags.TwoSided) == 0 || l.Sides.BackSector < 0)
                continue;

            var cand = map.Sectors[l.Sides.BackSector];

            if (cand.Index != s1.Index)
                return cand;
        }

        return null;
    }

    private void SpawnDonutRing(LevelSector s1, LevelSector s2, LevelSector s3)
    {
        var (_, rising) = thinkers.Allocate();
        rising.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Floor,
            SectorIndex = s2.Index,
            Direction = 1,
            Speed = FloorSpeed / 2,
            TargetHeight = s3.Metrics.FloorHeight,
            SubType = 99,
        };
        rising.SectorAux = new() { NewFlat = s3.Metrics.FloorPic, NewSpecial = 0 };
        rising.IsSectorThinker = true;
        s2.Audio.SpecialThinkerSlot = rising.Slot;

        SpawnSimpleFloor(s1, -1, FloorSpeed / 2, s3.Metrics.FloorHeight, false);
    }

    private void SpawnFloorThinker(LevelSector sec, int lineIndex, int floorType)
    {
        var dir = floorType is 0 or 1 or 9 or 11 ? -1 : 1;
        var speed = floorType is 9 or 10 ? FloorSpeed * 4 : FloorSpeed;
        var crush = floorType == 5;
        var dest = ComputeFloorDest(sec, floorType);
        var (_, ent) = thinkers.Allocate();
        var newFlat = -1;
        var newSpec = (short)-1;

        if (floorType == 12 && lineIndex >= 0)
        {
            var frontSec = map.Sectors[map.Linedefs[lineIndex].Sides.FrontSector];
            sec.Metrics.FloorPic = frontSec.Metrics.FloorPic;
            sec.Metrics.Special = frontSec.Metrics.Special;
        }
        else if (floorType == 11)
            FindLowerAndChangeTarget(sec, dest, out newFlat, out newSpec);

        ent.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Floor,
            SectorIndex = sec.Index,
            SubType = floorType,
            Direction = dir,
            Speed = speed,
            TargetHeight = dest,
        };
        ent.SectorAux = new() { Crush = crush, NewFlat = newFlat, NewSpecial = newSpec };
        ent.IsSectorThinker = true;
        sec.Audio.SpecialThinkerSlot = ent.Slot;
    }

    private int ComputeFloorDest(LevelSector sec, int floorType)
    {
        if (floorType is 2 or 5)
        {
            var ceil = Math.Min(geom.FindLowestCeilingSurrounding(sec), sec.Metrics.CeilingHeight);
            return floorType == 5 ? ceil - 8 * Fixed16.FracUnit : ceil;
        }

        if (floorType == 9)
        {
            var high = geom.FindHighestFloorSurrounding(sec);
            return high != sec.Metrics.FloorHeight ? high + 8 * Fixed16.FracUnit : high;
        }

        return floorType switch
        {
            0 => geom.FindHighestFloorSurrounding(sec),
            1 or 11 => geom.FindLowestFloorSurrounding(sec),
            3 => geom.FindLowestCeilingSurrounding(sec) - 8 * Fixed16.FracUnit,
            4 or 10 => geom.FindNextHighestFloor(sec, sec.Metrics.FloorHeight),
            6 or 12 => sec.Metrics.FloorHeight + 24 * Fixed16.FracUnit,
            7 => sec.Metrics.FloorHeight + 512 * Fixed16.FracUnit,
            8 => sec.Metrics.FloorHeight + FindShortestLowerTexture(sec),
            _ => geom.FindLowestFloorSurrounding(sec),
        };
    }

    private void FindLowerAndChangeTarget(LevelSector sec, int dest, out int newFlat, out short newSpec)
    {
        newFlat = sec.Metrics.FloorPic;
        newSpec = 0;

        foreach (var lineIdx in sec.Lines)
        {
            ref readonly var l = ref map.Linedefs[lineIdx];

            if ((l.Flags & DoomLineFlags.TwoSided) == 0 || l.Sides.BackSector < 0)
                continue;

            var other = l.Sides.FrontSector == sec.Index
                ? map.Sectors[l.Sides.BackSector]
                : map.Sectors[l.Sides.FrontSector];

            if (other.Metrics.FloorHeight == dest)
            {
                newFlat = other.Metrics.FloorPic;
                newSpec = other.Metrics.Special;
                return;
            }
        }
    }

    private void SpawnSimpleFloor(LevelSector sec, int dir, int speed, int dest, bool crush)
    {
        var (_, ent) = thinkers.Allocate();
        ent.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Floor,
            SectorIndex = sec.Index,
            Direction = dir,
            Speed = speed,
            TargetHeight = dest,
        };
        ent.SectorAux = new() { Crush = crush, NewFlat = -1, NewSpecial = -1 };
        ent.IsSectorThinker = true;
        sec.Audio.SpecialThinkerSlot = ent.Slot;
    }

    private int FindShortestLowerTexture(LevelSector sec)
    {
        var minHeight = int.MaxValue;
        var textures = wadContent.Textures;

        foreach (var lineIdx in sec.Lines)
        {
            ref readonly var l = ref map.Linedefs[lineIdx];

            if ((l.Flags & DoomLineFlags.TwoSided) == 0)
                continue;

            minHeight = UpdateShortestLowerTex(minHeight, l.Sides.RightSidedef, textures);
            minHeight = UpdateShortestLowerTex(minHeight, l.Sides.LeftSidedef, textures);
        }

        return minHeight;
    }

    private int UpdateShortestLowerTex(int minHeight, int sideIndex, WadTextureCatalog textures)
    {
        if (sideIndex < 0)
            return minHeight;

        var tex = map.Sidedefs[sideIndex].BottomTexture;
        return (uint)tex < (uint)textures.TextureCount
            ? Math.Min(minHeight, textures.GetTexture(tex).Height << Fixed16.FracBits)
            : minHeight;
    }
}

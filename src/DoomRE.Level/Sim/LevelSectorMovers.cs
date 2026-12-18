namespace DoomRE;

/// <summary>Facade dispatching door, floor, stair, ceiling/crusher, and plat thinkers (<c>p_doors/floor/ceilng/plats.c</c>).</summary>
[Level]
public class LevelSectorMovers(
    LevelDoorMovers doors,
    LevelFloorMovers floors,
    LevelCeilingPlatMovers ceilingPlats)
{
    public const int DoorSpeed = LevelDoorMovers.DoorSpeed;
    public const int DoorWait = LevelDoorMovers.DoorWait;
    public const int FloorSpeed = LevelFloorMovers.FloorSpeed;
    public const int CeilingSpeed = LevelCeilingPlatMovers.CeilingSpeed;
    public const int PlatSpeed = LevelCeilingPlatMovers.PlatSpeed;
    public const int PlatWait = LevelCeilingPlatMovers.PlatWait;

    /// <summary>Dispatches one tick for a Door, Floor, Ceiling, or Plat thinker Ent.</summary>
    public void TickMover(EntMutIdx ent)
    {
        switch (ent.SectorThinker.Kind)
        {
            case LevelSectorThinkerKind.Door: doors.TickDoor(ent); break;
            case LevelSectorThinkerKind.Floor: floors.TickFloor(ent); break;
            case LevelSectorThinkerKind.Ceiling: ceilingPlats.TickCeiling(ent); break;
            case LevelSectorThinkerKind.Plat: ceilingPlats.TickPlat(ent); break;
        }
    }

    /// <summary>Opens/closes tagged doors (<c>EV_DoDoor</c>).</summary>
    public bool DoDoor(short tag, int doorType) => doors.DoDoor(tag, doorType);

    /// <summary>Operates a manual D1/DR door on the back sector of <paramref name="lineIndex"/> (<c>EV_VerticalDoor</c>).</summary>
    public void VerticalDoor(int lineIndex, EntMutIdx activator) => doors.VerticalDoor(lineIndex, activator);

    /// <summary>Moves tagged floors (<c>EV_DoFloor</c>).</summary>
    public bool DoFloor(int lineIndex, int floorType) => floors.DoFloor(lineIndex, floorType);

    /// <summary>Moves floors matching <paramref name="tag"/> without requiring a trigger linedef (used by <c>A_BossDeath</c>).</summary>
    public bool DoFloorByTag(short tag, int floorType) => floors.DoFloorByTag(tag, floorType);

    /// <summary>Builds ascending stairs from tagged starting sectors (<c>EV_BuildStairs</c>).</summary>
    public bool BuildStairs(short tag, bool turbo) => floors.BuildStairs(tag, turbo);

    /// <summary>Raises pillar and lowers surrounding ring (<c>EV_DoDonut</c>).</summary>
    public bool DoDonut(short tag) => floors.DoDonut(tag);

    /// <summary>Starts or resumes tagged ceilings and crushers (<c>EV_DoCeiling</c>).</summary>
    public bool DoCeiling(short tag, int ceilingType) => ceilingPlats.DoCeiling(tag, ceilingType);

    /// <summary>Pauses active crushers matching <paramref name="tag"/> (<c>EV_CeilingCrushStop</c>).</summary>
    public bool StopCeilingCrush(short tag) => ceilingPlats.StopCeilingCrush(tag);

    /// <summary>Starts or activates tagged moving platforms/lifts (<c>EV_DoPlat</c>).</summary>
    public bool DoPlat(int lineIndex, int platType, int amount) => ceilingPlats.DoPlat(lineIndex, platType, amount);

    /// <summary>Pauses active perpetual lifts matching <paramref name="tag"/> (<c>EV_StopPlat</c>).</summary>
    public void StopPlat(short tag) => ceilingPlats.StopPlat(tag);

    /// <summary>Spawns automatic map-start doors (sector special 10/14).</summary>
    public void SpawnInitialDoors() => doors.SpawnInitialDoors();
}

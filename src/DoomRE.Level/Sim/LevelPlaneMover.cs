namespace DoomRE;

/// <summary>Moving sector floor/ceiling plane stepping and actor crushing (<c>p_floor.c</c>/<c>p_map.c</c>).</summary>
[Level]
public class LevelPlaneMover(
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelThingLinks links,
    LevelMobjSpawner spawner,
    LevelCollision collision,
    LevelDamage damage)
{
    private int crushState;
    private int levelTime;

    /// <summary>Updates the current map tick used for crusher damage cadence (<c>leveltime</c>).</summary>
    public void SetLevelTime(int ticks) => levelTime = ticks;

    /// <summary>Moves a sector floor (0) or ceiling (1) toward <paramref name="dest"/> (<c>T_MovePlane</c>).</summary>
    public LevelPlaneResult MovePlane(
        LevelSector sector,
        int speed,
        int dest,
        bool crush,
        int floorOrCeiling,
        int direction)
    {
        if (floorOrCeiling == 0)
            return direction < 0
                ? MoveFloorDown(sector, speed, dest, crush)
                : MoveFloorUp(sector, speed, dest, crush);

        return direction < 0
            ? MoveCeilingDown(sector, speed, dest, crush)
            : MoveCeilingUp(sector, speed, dest, crush);
    }

    /// <summary>Refits all things overlapping <paramref name="sector"/> after a height change (<c>P_ChangeSector</c>).</summary>
    public bool ChangeSector(LevelSector sector, bool crunch)
    {
        crushState = 0;
        var box = sector.Audio.BlockBox;
        var grid = map.Blockmap.GridSize;

        for (var bx = box.Min.X; bx <= box.Max.X && bx < grid.X; bx++)
        {
            for (var by = box.Min.Y; by <= box.Max.Y && by < grid.Y; by++)
            {
                var list = links.GetBlockThings(bx, by);

                for (var i = list.Count - 1; i >= 0; i--)
                {
                    if (i < list.Count && thinkers.TryGet(list[i], out var ent))
                        AdjustSectorThing(ent, crunch);
                }
            }
        }

        return crushState != 0;
    }

    private LevelPlaneResult MoveFloorDown(LevelSector sector, int speed, int dest, bool crush)
    {
        var lastPos = sector.Metrics.FloorHeight;

        if (lastPos - speed < dest)
        {
            sector.Metrics.FloorHeight = dest;

            if (ChangeSector(sector, crush))
            {
                sector.Metrics.FloorHeight = lastPos;
                ChangeSector(sector, crush);
            }

            return LevelPlaneResult.PastDest;
        }

        sector.Metrics.FloorHeight = lastPos - speed;

        if (ChangeSector(sector, crush))
        {
            sector.Metrics.FloorHeight = lastPos;
            ChangeSector(sector, crush);
            return LevelPlaneResult.Crushed;
        }

        return LevelPlaneResult.Ok;
    }

    private LevelPlaneResult MoveFloorUp(LevelSector sector, int speed, int dest, bool crush)
    {
        var lastPos = sector.Metrics.FloorHeight;

        if (lastPos + speed > dest)
        {
            sector.Metrics.FloorHeight = dest;

            if (ChangeSector(sector, crush))
            {
                sector.Metrics.FloorHeight = lastPos;
                ChangeSector(sector, crush);
            }

            return LevelPlaneResult.PastDest;
        }

        sector.Metrics.FloorHeight = lastPos + speed;

        if (ChangeSector(sector, crush))
        {
            if (crush)
                return LevelPlaneResult.Crushed;

            sector.Metrics.FloorHeight = lastPos;
            ChangeSector(sector, crush);
            return LevelPlaneResult.Crushed;
        }

        return LevelPlaneResult.Ok;
    }

    private LevelPlaneResult MoveCeilingDown(LevelSector sector, int speed, int dest, bool crush)
    {
        var lastPos = sector.Metrics.CeilingHeight;

        if (lastPos - speed < dest)
        {
            sector.Metrics.CeilingHeight = dest;

            if (ChangeSector(sector, crush))
            {
                sector.Metrics.CeilingHeight = lastPos;
                ChangeSector(sector, crush);
            }

            return LevelPlaneResult.PastDest;
        }

        sector.Metrics.CeilingHeight = lastPos - speed;

        if (ChangeSector(sector, crush))
        {
            if (crush)
                return LevelPlaneResult.Crushed;

            sector.Metrics.CeilingHeight = lastPos;
            ChangeSector(sector, crush);
            return LevelPlaneResult.Crushed;
        }

        return LevelPlaneResult.Ok;
    }

    private LevelPlaneResult MoveCeilingUp(LevelSector sector, int speed, int dest, bool crush)
    {
        var lastPos = sector.Metrics.CeilingHeight;

        if (lastPos + speed > dest)
        {
            sector.Metrics.CeilingHeight = dest;

            if (ChangeSector(sector, crush))
            {
                sector.Metrics.CeilingHeight = lastPos;
                ChangeSector(sector, crush);
            }

            return LevelPlaneResult.PastDest;
        }

        sector.Metrics.CeilingHeight = lastPos + speed;
        ChangeSector(sector, crush);
        return LevelPlaneResult.Ok;
    }

    private void AdjustSectorThing(EntMutIdx ent, bool crunch)
    {
        if (ThingHeightClip(ent))
            return;

        if (ent.Health <= 0)
        {
            ent.State = DoomStateId.S_GIBS;
            var gib = DoomInfoCatalog.GetState(DoomStateId.S_GIBS);
            ent.Sprite = gib.Sprite;
            ent.Frame = gib.Frame;
            ent.Tics = gib.Tics;
            ent.Flags &= ~DoomMobjFlags.Solid;
            ent.Height = 0;
            ent.Radius = 0;
            return;
        }

        if ((ent.Flags & DoomMobjFlags.Dropped) != 0)
        {
            links.UnsetThingPosition(ent);
            thinkers.MarkRemoved(ent.Slot);
            return;
        }

        if ((ent.Flags & DoomMobjFlags.Shootable) == 0)
            return;

        crushState = 1;

        if (crunch && (levelTime & 3) == 0)
        {
            damage.DamageMobj(ent, -1, -1, 10);
            var bloodPos = (ent.Position.X, ent.Position.Y, ent.Position.Z + ent.Height / 2);
            var blood = spawner.SpawnMobj(bloodPos, DoomMobjType.MT_BLOOD);
            var momX = (random.PRandom() - random.PRandom()) << 12;
            var momY = (random.PRandom() - random.PRandom()) << 12;
            blood.Momentum = (momX, momY, blood.Momentum.Z);
        }
    }

    private bool ThingHeightClip(EntMutIdx ent)
    {
        var onFloor = ent.Position.Z == ent.FloorZ;
        collision.CheckPosition(ent, (ent.Position.X, ent.Position.Y));
        ent.FloorZ = collision.CheckFloorZ;
        ent.CeilingZ = collision.CheckCeilingZ;

        if (onFloor)
            ent.Position = (ent.Position.X, ent.Position.Y, ent.FloorZ);
        else if (ent.Position.Z + ent.Height > ent.CeilingZ)
            ent.Position = (ent.Position.X, ent.Position.Y, ent.CeilingZ - ent.Height);

        return ent.CeilingZ - ent.FloorZ >= ent.Height;
    }
}

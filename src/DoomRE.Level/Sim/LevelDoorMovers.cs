namespace DoomRE;

/// <summary>Door sector thinkers and manual/tagged door activation (<c>p_doors.c</c>).</summary>
[Level]
public class LevelDoorMovers(
    WorldSession session,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelGeomQueries geom,
    LevelPlaneMover planeMover,
    LevelEvents events)
{
    public const int DoorSpeed = 2 * Fixed16.FracUnit;
    public const int DoorWait = 150;

    /// <summary>
    /// Opens/closes tagged doors (<c>EV_DoDoor</c>).
    /// Types: 0=Normal, 1=Close30Open, 2=Close, 3=Open, 4=RaiseIn5, 5=BlazeRaise, 6=BlazeOpen, 7=BlazeClose.
    /// </summary>
    public bool DoDoor(short tag, int doorType)
    {
        var triggered = false;

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag || sec.Audio.SpecialThinkerSlot >= 0)
                continue;

            triggered = true;
            SpawnDoorThinker(sec, doorType);
        }

        return triggered;
    }

    /// <summary>Operates a manual D1/DR door on the back sector of <paramref name="lineIndex"/> (<c>EV_VerticalDoor</c>).</summary>
    public void VerticalDoor(int lineIndex, EntMutIdx activator)
    {
        ref var line = ref map.Linedefs[lineIndex];

        if (!CheckDoorKey(line.Special, activator) || line.Sides.BackSector < 0)
            return;

        var sec = map.Sectors[line.Sides.BackSector];

        if (TryReverseActiveDoor(sec, line.Special, activator))
            return;

        var doorType = line.Special switch
        {
            117 => 5,
            118 => 6,
            31 or 32 or 33 or 34 => 3,
            _ => 0,
        };

        if (line.Special is 31 or 32 or 33 or 34 or 118)
            line.Special = 0;

        SpawnDoorThinker(sec, doorType);
    }

    /// <summary>Spawns automatic map-start doors (sector special 10/14).</summary>
    public void SpawnInitialDoors()
    {
        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Special == 10)
            {
                SpawnDelayedDoor(sec, 2, 30 * WorldSession.TicRate);
                sec.Metrics.Special = 0;
            }
            else if (sec.Metrics.Special == 14)
            {
                SpawnDelayedDoor(sec, 4, 300 * WorldSession.TicRate);
                sec.Metrics.Special = 0;
            }
        }
    }

    /// <summary>Ticks one vertical door thinker Ent (<c>T_VerticalDoor</c>).</summary>
    public void TickDoor(EntMutIdx ent)
    {
        var d = ent.SectorThinker;
        var sec = map.Sectors[d.SectorIndex];

        if (d.Direction is 0 or 2)
        {
            TickWaitingDoor(ent, sec);
            return;
        }

        if (d.Direction < 0)
        {
            TickClosingDoor(ent, sec);
            return;
        }

        TickOpeningDoor(ent, sec);
    }

    private bool TryReverseActiveDoor(LevelSector sec, short special, EntMutIdx activator)
    {
        if (sec.Audio.SpecialThinkerSlot < 0 || !thinkers.TryGet(sec.Audio.SpecialThinkerSlot, out var existing))
            return false;

        if (special is not (1 or 26 or 27 or 28 or 117))
            return false;

        var d = existing.SectorThinker;

        if (d.Direction == -1)
            d.Direction = 1;
        else if (activator.PlayerIndex >= 0)
            d.Direction = -1;

        existing.SectorThinker = d;
        return true;
    }

    private void SpawnDoorThinker(LevelSector sec, int doorType)
    {
        var (_, ent) = thinkers.Allocate();
        var blaze = doorType is 5 or 6 or 7;
        var speed = blaze ? DoorSpeed * 4 : DoorSpeed;
        var dir = doorType is 1 or 2 or 7 ? -1 : 1;
        var topHeight = geom.FindLowestCeilingSurrounding(sec) - 4 * Fixed16.FracUnit;
        var sfx = dir < 0
            ? (blaze ? DoomSfxId.sfx_bdcls : DoomSfxId.sfx_dorcls)
            : (blaze ? DoomSfxId.sfx_bdopn : DoomSfxId.sfx_doropn);

        events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), sfx);
        ent.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Door,
            SectorIndex = sec.Index,
            SubType = doorType,
            Direction = dir,
            Speed = speed,
            TargetHeight = topHeight,
        };
        ent.SectorAux = new() { WaitTics = DoorWait };
        ent.IsSectorThinker = true;
        sec.Audio.SpecialThinkerSlot = ent.Slot;
    }

    private void SpawnDelayedDoor(LevelSector sec, int doorType, int waitTics)
    {
        var (_, ent) = thinkers.Allocate();
        var top = geom.FindLowestCeilingSurrounding(sec) - 4 * Fixed16.FracUnit;
        ent.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Door,
            SectorIndex = sec.Index,
            SubType = doorType,
            Direction = 2,
            Speed = DoorSpeed,
            TargetHeight = top,
            Counter = waitTics,
        };
        ent.SectorAux = new() { WaitTics = DoorWait };
        ent.IsSectorThinker = true;
        sec.Audio.SpecialThinkerSlot = ent.Slot;
    }

    private void TickWaitingDoor(EntMutIdx ent, LevelSector sec)
    {
        var d = ent.SectorThinker;
        var blaze = d.SubType is 5 or 6 or 7;

        if (--d.Counter <= 0)
        {
            if (d.Direction == 0)
            {
                d.Direction = d.SubType == 1 ? 1 : -1;
                var sfx = d.Direction > 0 ? DoomSfxId.sfx_doropn : (blaze ? DoomSfxId.sfx_bdcls : DoomSfxId.sfx_dorcls);
                events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), sfx);
            }
            else
            {
                d.Direction = d.SubType == 4 ? 1 : -1;
                var sfx = d.Direction > 0 ? DoomSfxId.sfx_doropn : DoomSfxId.sfx_dorcls;
                events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), sfx);
            }
        }

        ent.SectorThinker = d;
    }

    private void TickClosingDoor(EntMutIdx ent, LevelSector sec)
    {
        var d = ent.SectorThinker;
        var res = planeMover.MovePlane(sec, d.Speed, sec.Metrics.FloorHeight, false, 1, -1);

        if (res == LevelPlaneResult.PastDest)
        {
            if (d.SubType == 1)
            {
                d.Direction = 0;
                d.Counter = 30 * WorldSession.TicRate;
                ent.SectorThinker = d;
            }
            else RemoveSectorThinker(sec, ent.Slot);
        }
        else if (res == LevelPlaneResult.Crushed && d.SubType is not (2 or 7))
        {
            d.Direction = 1;
            events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_doropn);
            ent.SectorThinker = d;
        }
    }

    private void TickOpeningDoor(EntMutIdx ent, LevelSector sec)
    {
        var d = ent.SectorThinker;
        var res = planeMover.MovePlane(sec, d.Speed, d.TargetHeight, false, 1, 1);

        if (res != LevelPlaneResult.PastDest)
            return;

        if (d.SubType is 0 or 5)
        {
            d.Direction = 0;
            d.Counter = ent.SectorAux.WaitTics;
            ent.SectorThinker = d;
        }
        else RemoveSectorThinker(sec, ent.Slot);
    }

    private bool CheckDoorKey(short special, EntMutIdx activator)
    {
        if (activator.PlayerIndex < 0)
            return special == 1;

        var player = session.Players[activator.PlayerIndex];

        if (special is 26 or 32 && !player.Cards[(int)DoomCard.BlueCard] && !player.Cards[(int)DoomCard.BlueSkull])
        {
            player.Data.Message = "You need a blue key to open this door";
            events.EmitGlobalSound(DoomSfxId.sfx_oof);
            return false;
        }

        if (special is 27 or 34 && !player.Cards[(int)DoomCard.YellowCard] && !player.Cards[(int)DoomCard.YellowSkull])
        {
            player.Data.Message = "You need a yellow key to open this door";
            events.EmitGlobalSound(DoomSfxId.sfx_oof);
            return false;
        }

        if (special is 28 or 33 && !player.Cards[(int)DoomCard.RedCard] && !player.Cards[(int)DoomCard.RedSkull])
        {
            player.Data.Message = "You need a red key to open this door";
            events.EmitGlobalSound(DoomSfxId.sfx_oof);
            return false;
        }

        return true;
    }

    private void RemoveSectorThinker(LevelSector sec, int slot)
    {
        sec.Audio.SpecialThinkerSlot = -1;
        thinkers.MarkRemoved(slot);
    }
}

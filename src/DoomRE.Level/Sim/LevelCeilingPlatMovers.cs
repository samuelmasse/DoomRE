namespace DoomRE;

/// <summary>Ceiling, crusher, and platform/lift sector thinkers (<c>p_ceilng.c</c>/<c>p_plats.c</c>).</summary>
[Level]
public class LevelCeilingPlatMovers(
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelGeomQueries geom,
    LevelPlaneMover planeMover,
    LevelEvents events)
{
    public const int CeilingSpeed = Fixed16.FracUnit;
    public const int PlatSpeed = Fixed16.FracUnit;
    public const int PlatWait = 3 * WorldSession.TicRate;

    /// <summary>Starts or resumes tagged ceilings and crushers (<c>EV_DoCeiling</c>).</summary>
    public bool DoCeiling(short tag, int ceilingType)
    {
        var triggered = false;

        if (ceilingType is 2 or 3 or 4)
            triggered = ResumeStashed(tag, LevelSectorThinkerKind.Ceiling);

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag || sec.Audio.SpecialThinkerSlot >= 0)
                continue;

            triggered = true;
            SpawnCeilingThinker(sec, tag, ceilingType);
        }

        return triggered;
    }

    /// <summary>Pauses active crushers matching <paramref name="tag"/> (<c>EV_CeilingCrushStop</c>).</summary>
    public bool StopCeilingCrush(short tag) => PauseTaggedThinkers(tag, LevelSectorThinkerKind.Ceiling);

    /// <summary>Starts or activates tagged moving platforms/lifts (<c>EV_DoPlat</c>).</summary>
    public bool DoPlat(int lineIndex, int platType, int amount)
    {
        ref readonly var line = ref map.Linedefs[lineIndex];
        var triggered = false;

        if (platType == 0)
            triggered = ResumeStashed(line.Tag, LevelSectorThinkerKind.Plat);

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != line.Tag || sec.Audio.SpecialThinkerSlot >= 0)
                continue;

            triggered = true;
            SpawnPlatThinker(sec, lineIndex, platType, amount);
        }

        return triggered;
    }

    /// <summary>Pauses active perpetual lifts matching <paramref name="tag"/> (<c>EV_StopPlat</c>).</summary>
    public void StopPlat(short tag) => PauseTaggedThinkers(tag, LevelSectorThinkerKind.Plat);

    /// <summary>Ticks one ceiling or crusher thinker Ent (<c>T_MoveCeiling</c>).</summary>
    public void TickCeiling(EntMutIdx ent)
    {
        var d = ent.SectorThinker;
        var aux = ent.SectorAux;

        if (d.Direction == 0)
            return;

        var sec = map.Sectors[d.SectorIndex];
        var dest = d.Direction > 0
            ? Math.Max(d.TargetHeight, d.SecondaryHeight)
            : Math.Min(d.TargetHeight, d.SecondaryHeight);
        var res = planeMover.MovePlane(sec, d.Speed, dest, aux.Crush, 1, d.Direction);

        if (d.SubType != 4 && (session.State.Totals.GameTic & 7) == 0)
            events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_stnmov);

        if (res == LevelPlaneResult.PastDest)
        {
            if (d.SubType is 2 or 3 or 4)
            {
                d.Direction = -d.Direction;

                if (d.SubType == 4)
                    events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_pstop);

                ent.SectorThinker = d;
            }
            else RemoveSectorThinker(sec, ent.Slot);
        }
        else if (res == LevelPlaneResult.Crushed && d.SubType is 2 or 4)
        {
            d.Speed = CeilingSpeed / 8;
            ent.SectorThinker = d;
        }
    }

    /// <summary>Ticks one platform/lift thinker Ent (<c>T_PlatRaise</c>).</summary>
    public void TickPlat(EntMutIdx ent)
    {
        var d = ent.SectorThinker;
        var aux = ent.SectorAux;

        if (d.Direction == 0)
            return;

        var sec = map.Sectors[d.SectorIndex];

        if (d.Direction == 2)
        {
            if (--d.Counter <= 0)
            {
                d.Direction = sec.Metrics.FloorHeight == d.SecondaryHeight ? 1 : -1;
                events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_pstart);
            }

            ent.SectorThinker = d;
            return;
        }

        var dest = d.Direction > 0 ? d.TargetHeight : d.SecondaryHeight;
        var res = planeMover.MovePlane(sec, d.Speed, dest, false, 0, d.Direction);

        if (res == LevelPlaneResult.Crushed && d.Direction > 0)
        {
            d.Direction = -1;
            ent.SectorThinker = d;
            return;
        }

        if (res != LevelPlaneResult.PastDest)
            return;

        events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), DoomSfxId.sfx_pstop);

        if (d.Direction > 0 && d.SubType is 1 or 2 or 3 or 4)
        {
            if (aux.NewFlat >= 0)
                sec.Metrics.FloorPic = aux.NewFlat;

            RemoveSectorThinker(sec, ent.Slot);
            return;
        }

        d.Direction = 2;
        d.Counter = aux.WaitTics;
        ent.SectorThinker = d;
    }

    private void SpawnCeilingThinker(LevelSector sec, short tag, int ceilingType)
    {
        var (_, ent) = thinkers.Allocate();
        var crush = ceilingType is 2 or 3 or 4;
        var speed = ceilingType == 3 ? CeilingSpeed * 2 : CeilingSpeed;
        var top = ceilingType == 1 ? geom.FindHighestCeilingSurrounding(sec) : sec.Metrics.CeilingHeight;
        var bottom = ceilingType == 0
            ? sec.Metrics.FloorHeight
            : sec.Metrics.FloorHeight + 8 * Fixed16.FracUnit;
        var dir = ceilingType == 1 ? 1 : -1;

        ent.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Ceiling,
            SectorIndex = sec.Index,
            SubType = ceilingType,
            Direction = dir,
            Speed = speed,
            TargetHeight = dir > 0 ? top : bottom,
            SecondaryHeight = dir > 0 ? bottom : top,
        };
        ent.SectorAux = new() { Crush = crush, Tag = tag, OldDirection = dir };
        ent.IsSectorThinker = true;
        sec.Audio.SpecialThinkerSlot = ent.Slot;
    }

    private void SpawnPlatThinker(LevelSector sec, int lineIndex, int platType, int amount)
    {
        var (_, ent) = thinkers.Allocate();
        var front = map.Sectors[map.Linedefs[lineIndex].Sides.FrontSector];
        var low = Math.Min(geom.FindLowestFloorSurrounding(sec), sec.Metrics.FloorHeight);
        var high = sec.Metrics.FloorHeight;
        var speed = PlatSpeed * 4;
        var dir = -1;
        var waitTics = PlatWait;

        if (platType == 0)
        {
            speed = PlatSpeed;
            high = Math.Max(geom.FindHighestFloorSurrounding(sec), sec.Metrics.FloorHeight);
            dir = (random.PRandom() & 1) == 0 ? 1 : -1;
        }
        else if (platType == 2)
            speed = PlatSpeed * 8;
        else if (platType is 3 or 4)
        {
            speed = PlatSpeed / 2;
            high = platType == 3
                ? sec.Metrics.FloorHeight + amount * Fixed16.FracUnit
                : geom.FindNextHighestFloor(sec, sec.Metrics.FloorHeight);
            low = sec.Metrics.FloorHeight;
            dir = 1;
            waitTics = 0;
            sec.Metrics.FloorPic = front.Metrics.FloorPic;

            if (platType == 4)
                sec.Metrics.Special = 0;
        }

        var sfx = platType is 3 or 4 ? DoomSfxId.sfx_stnmov : DoomSfxId.sfx_pstart;
        events.EmitSectorSound(sec.Index, (sec.Audio.SoundOrigin.X, sec.Audio.SoundOrigin.Y), sfx);
        ent.SectorThinker = new()
        {
            Kind = LevelSectorThinkerKind.Plat,
            SectorIndex = sec.Index,
            SubType = platType,
            Direction = dir,
            Speed = speed,
            TargetHeight = high,
            SecondaryHeight = low,
        };
        ent.SectorAux = new() { WaitTics = waitTics, Tag = map.Linedefs[lineIndex].Tag, NewFlat = -1 };
        ent.IsSectorThinker = true;
        sec.Audio.SpecialThinkerSlot = ent.Slot;
    }

    private bool PauseTaggedThinkers(short tag, LevelSectorThinkerKind kind)
    {
        var stopped = false;

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag || sec.Audio.SpecialThinkerSlot < 0)
                continue;

            if (!thinkers.TryGet(sec.Audio.SpecialThinkerSlot, out var ent)
                || ent.SectorThinker.Kind != kind
                || ent.SectorThinker.Direction == 0)
                continue;

            var d = ent.SectorThinker;
            var aux = ent.SectorAux;
            aux.OldDirection = d.Direction;
            d.Direction = 0;
            ent.SectorThinker = d;
            ent.SectorAux = aux;
            stopped = true;
        }

        return stopped;
    }

    private bool ResumeStashed(short tag, LevelSectorThinkerKind kind)
    {
        var resumed = false;

        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag || sec.Audio.SpecialThinkerSlot < 0)
                continue;

            if (!thinkers.TryGet(sec.Audio.SpecialThinkerSlot, out var ent)
                || ent.SectorThinker.Kind != kind
                || ent.SectorThinker.Direction != 0)
                continue;

            var d = ent.SectorThinker;
            d.Direction = ent.SectorAux.OldDirection;
            ent.SectorThinker = d;
            resumed = true;
        }

        return resumed;
    }

    private void RemoveSectorThinker(LevelSector sec, int slot)
    {
        sec.Audio.SpecialThinkerSlot = -1;
        thinkers.MarkRemoved(slot);
    }
}

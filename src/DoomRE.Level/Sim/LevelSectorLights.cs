namespace DoomRE;

/// <summary>Sector lighting thinkers: fire flicker, random flash, strobe, and glow (<c>p_lights.c</c>).</summary>
[Level]
public class LevelSectorLights(
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelGeomQueries geom)
{
    private const int GlowSpeed = 8;
    private const int StrobeBright = 5;
    private const int FastDark = 15;
    private const int SlowDark = 35;

    /// <summary>Spawns initial sector light thinkers based on map sector specials (<c>P_SpawnSpecials</c>).</summary>
    public void SpawnInitialLights()
    {
        foreach (var sec in map.Sectors)
        {
            switch (sec.Metrics.Special)
            {
                case 1: SpawnLightFlash(sec); break;
                case 2: SpawnStrobeFlash(sec, FastDark, false); break;
                case 3: SpawnStrobeFlash(sec, SlowDark, false); break;
                case 4:
                    SpawnStrobeFlash(sec, FastDark, false);
                    sec.Metrics.Special = 4;
                    break;
                case 8: SpawnGlowingLight(sec); break;
                case 12: SpawnStrobeFlash(sec, SlowDark, true); break;
                case 13: SpawnStrobeFlash(sec, FastDark, true); break;
                case 17: SpawnFireFlicker(sec); break;
            }
        }
    }

    /// <summary>Ticks one lighting sector thinker Ent.</summary>
    public void TickLight(EntMutIdx ent)
    {
        var data = ent.SectorThinker;
        var aux = ent.SectorAux;
        var sec = map.Sectors[data.SectorIndex];

        if (data.Kind == LevelSectorThinkerKind.Glow)
        {
            TickGlow(ent, sec, data, aux);
            return;
        }

        if (--data.Counter > 0)
        {
            ent.SectorThinker = data;
            return;
        }

        if (data.Kind == LevelSectorThinkerKind.FireFlicker)
        {
            sec.Metrics.LightLevel = Math.Max(aux.MinValue, aux.MaxValue - (random.PRandom() & 3) * 16);
            data.Counter = 4;
        }
        else if (data.Kind == LevelSectorThinkerKind.LightFlash)
            StepFlashLight(sec, ref data, in aux);
        else if (data.Kind == LevelSectorThinkerKind.Strobe)
            StepStrobeLight(sec, ref data, in aux);

        ent.SectorThinker = data;
    }

    private void StepFlashLight(LevelSector sec, ref LevelSectorThinkerData data, in LevelSectorThinkerAux aux)
    {
        if (sec.Metrics.LightLevel == aux.MaxValue)
        {
            sec.Metrics.LightLevel = aux.MinValue;
            data.Counter = (random.PRandom() & 7) + 1;
        }
        else
        {
            sec.Metrics.LightLevel = aux.MaxValue;
            data.Counter = (random.PRandom() & 64) + 1;
        }
    }

    private static void StepStrobeLight(LevelSector sec, ref LevelSectorThinkerData data, in LevelSectorThinkerAux aux)
    {
        if (sec.Metrics.LightLevel == aux.MinValue)
        {
            sec.Metrics.LightLevel = aux.MaxValue;
            data.Counter = StrobeBright;
        }
        else
        {
            sec.Metrics.LightLevel = aux.MinValue;
            data.Counter = aux.WaitTics;
        }
    }

    /// <summary>Starts strobing lights on all sectors matching <paramref name="tag"/> (<c>EV_StartLightStrobing</c>).</summary>
    public void StartLightStrobing(short tag)
    {
        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag == tag && sec.Audio.SpecialThinkerSlot < 0)
                SpawnStrobeFlash(sec, SlowDark, false);
        }
    }

    /// <summary>Sets light level on tagged sectors to lowest neighboring light (<c>EV_TurnTagLightsOff</c>).</summary>
    public void TurnTagLightsOff(short tag)
    {
        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag == tag)
                sec.Metrics.LightLevel = geom.FindMinSurroundingLight(sec, sec.Metrics.LightLevel);
        }
    }

    /// <summary>Raises tagged sector light levels to <paramref name="bright"/> or highest neighbor (<c>EV_LightTurnOn</c>).</summary>
    public void LightTurnOn(short tag, int bright)
    {
        foreach (var sec in map.Sectors)
        {
            if (sec.Metrics.Tag != tag)
                continue;

            var target = bright;

            if (target == 0)
            {
                foreach (var lineIdx in sec.Lines)
                {
                    var other = geom.GetNextSector(lineIdx, sec.Index);

                    if (other != null && other.Metrics.LightLevel > target)
                        target = other.Metrics.LightLevel;
                }
            }

            sec.Metrics.LightLevel = target;
        }
    }

    private void TickGlow(EntMutIdx ent, LevelSector sec, LevelSectorThinkerData data, LevelSectorThinkerAux aux)
    {
        if (data.Direction < 0)
        {
            sec.Metrics.LightLevel -= GlowSpeed;

            if (sec.Metrics.LightLevel <= aux.MinValue)
            {
                sec.Metrics.LightLevel += GlowSpeed;
                data.Direction = 1;
            }
        }
        else
        {
            sec.Metrics.LightLevel += GlowSpeed;

            if (sec.Metrics.LightLevel >= aux.MaxValue)
            {
                sec.Metrics.LightLevel -= GlowSpeed;
                data.Direction = -1;
            }
        }

        ent.SectorThinker = data;
    }

    private void SpawnFireFlicker(LevelSector sec)
    {
        sec.Metrics.Special = 0;
        var min = geom.FindMinSurroundingLight(sec, sec.Metrics.LightLevel) + 16;
        SpawnLightEnt(LevelSectorThinkerKind.FireFlicker, sec.Index, 4, 0, min, sec.Metrics.LightLevel, 0);
    }

    private void SpawnLightFlash(LevelSector sec)
    {
        sec.Metrics.Special = 0;
        var min = geom.FindMinSurroundingLight(sec, sec.Metrics.LightLevel);
        var count = (random.PRandom() & 64) + 1;
        SpawnLightEnt(LevelSectorThinkerKind.LightFlash, sec.Index, count, 0, min, sec.Metrics.LightLevel, 0);
    }

    private void SpawnStrobeFlash(LevelSector sec, int darkTime, bool inSync)
    {
        sec.Metrics.Special = 0;
        var min = geom.FindMinSurroundingLight(sec, sec.Metrics.LightLevel);

        if (min == sec.Metrics.LightLevel)
            min = 0;

        var count = inSync ? 1 : (random.PRandom() & 7) + 1;
        SpawnLightEnt(LevelSectorThinkerKind.Strobe, sec.Index, count, 0, min, sec.Metrics.LightLevel, darkTime);
    }

    private void SpawnGlowingLight(LevelSector sec)
    {
        sec.Metrics.Special = 0;
        var min = geom.FindMinSurroundingLight(sec, sec.Metrics.LightLevel);
        SpawnLightEnt(LevelSectorThinkerKind.Glow, sec.Index, 0, -1, min, sec.Metrics.LightLevel, 0);
    }

    private void SpawnLightEnt(
        LevelSectorThinkerKind kind,
        int sectorIndex,
        int counter,
        int direction,
        int minLight,
        int maxLight,
        int waitTics)
    {
        var (_, ent) = thinkers.Allocate();
        ent.SectorThinker = new()
        {
            Kind = kind,
            SectorIndex = sectorIndex,
            Counter = counter,
            Direction = direction,
        };
        ent.SectorAux = new()
        {
            MinValue = minLight,
            MaxValue = maxLight,
            WaitTics = waitTics,
        };
        ent.IsSectorThinker = true;
    }
}

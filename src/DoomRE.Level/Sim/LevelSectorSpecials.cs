namespace DoomRE;

/// <summary>Texture animations, scrolling walls, hazard sectors, and linedef special coordination (<c>p_spec.c</c>).</summary>
[Level]
public class LevelSectorSpecials(
    AppWadContent wadContent,
    WorldRandom random,
    LevelMap map,
    LevelGeomQueries geom,
    LevelDamage damage,
    LevelSectorLights lights,
    LevelSectorMovers movers,
    LevelSwitchButtons switchButtons,
    LevelLineSpecials lineSpecials,
    LevelEvents events)
{
    public const int UseRange = 64 * Fixed16.FracUnit;

    private static readonly (bool IsWall, string Start, string End)[] AnimDefs =
    [
        (false, "NUKAGE1", "NUKAGE3"), (false, "FWATER1", "FWATER4"), (false, "SWATER1", "SWATER4"),
        (false, "LAVA1", "LAVA4"), (false, "BLOOD1", "BLOOD3"), (false, "RROCK05", "RROCK08"),
        (false, "SLIME01", "SLIME04"), (false, "SLIME05", "SLIME08"), (false, "SLIME09", "SLIME12"),
        (true, "BLODGR1", "BLODGR4"), (true, "SLADRIP1", "SLADRIP3"), (true, "BLODRIP1", "BLODRIP4"),
        (true, "FIREWALA", "FIREWALL"), (true, "GSTFONT1", "GSTFONT3"), (true, "FIRELAV3", "FIRELAVA"),
        (true, "FIREMAG1", "FIREMAG3"), (true, "FIREBLU1", "FIREBLU2"), (true, "ROCKRED1", "ROCKRED3"),
        (true, "BFALL1", "BFALL4"), (true, "SFALL1", "SFALL4"), (true, "WFALL1", "WFALL4"),
        (true, "DBRAIN1", "DBRAIN4"),
    ];

    private readonly List<AnimRange> anims = [];
    private readonly List<int> scrollLines = [];
    private EntMutIdx useActor;

    /// <summary>Initializes switch pairs, animated flats/walls, scrolling walls, and initial sector specials.</summary>
    public void Initialize()
    {
        switchButtons.Initialize();
        BuildAnimTables();

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            if (map.Linedefs[i].Special == 48)
                scrollLines.Add(i);
        }

        lights.SpawnInitialLights();
        movers.SpawnInitialDoors();
    }

    /// <summary>Advances scrolling walls, animated textures/flats, and active switch buttons (<c>P_UpdateSpecials</c>).</summary>
    public void UpdateSpecials(int levelTime)
    {
        foreach (var lineIdx in scrollLines)
        {
            var side = map.Linedefs[lineIdx].Sides.RightSidedef;

            if (side >= 0)
            {
                var off = map.Sidedefs[side].TextureOffset;
                map.Sidedefs[side].TextureOffset = (off.X + Fixed16.FracUnit, off.Y);
            }
        }

        foreach (var anim in anims)
        {
            for (var i = anim.BaseIndex; i < anim.BaseIndex + anim.Count; i++)
            {
                var pic = anim.BaseIndex + (((levelTime / 8) + i) % anim.Count);

                if (anim.IsWall)
                    map.TextureTranslation[i] = pic;
                else map.FlatTranslation[i] = pic;
            }
        }

        switchButtons.TickButtons();
    }

    /// <summary>Ticks one dynamic sector thinker Ent (lights or movers).</summary>
    public void TickSectorThinker(EntMutIdx ent)
    {
        var kind = ent.SectorThinker.Kind;

        if (kind is LevelSectorThinkerKind.Door or LevelSectorThinkerKind.Floor
            or LevelSectorThinkerKind.Ceiling or LevelSectorThinkerKind.Plat)
            movers.TickMover(ent);
        else lights.TickLight(ent);
    }

    /// <summary>Checks for usable linedefs up to 64 units in front of <paramref name="mo"/> (<c>P_UseLines</c>).</summary>
    public void UseLines(EntMutIdx mo)
    {
        useActor = mo;
        var start = (mo.Position.X, mo.Position.Y);
        var end = (
            start.X + (UseRange >> Fixed16.FracBits) * DoomTables.Cos(mo.Angle),
            start.Y + (UseRange >> Fixed16.FracBits) * DoomTables.Sin(mo.Angle));
        geom.PathTraverse(start, end, LevelTraceFlags.AddLines, UseTraverse);
    }

    /// <summary>Triggers a walk-over (W1/WR) linedef special (<c>P_CrossSpecialLine</c>).</summary>
    public void CrossSpecialLine(int lineIndex, int side, EntMutIdx thing) =>
        lineSpecials.CrossSpecialLine(lineIndex, side, thing);

    /// <summary>Triggers a player-used (S1/SR/D1/DR) linedef special (<c>P_UseSpecialLine</c>).</summary>
    public bool UseSpecialLine(EntMutIdx activator, int lineIndex, int side) =>
        lineSpecials.UseSpecialLine(activator, lineIndex, side);

    /// <summary>Triggers a gun-activated (G1/GR) linedef special (<c>P_ShootSpecialLine</c>).</summary>
    public void ShootSpecialLine(EntMutIdx shooter, int lineIndex) =>
        lineSpecials.ShootSpecialLine(shooter, lineIndex);

    /// <summary>Applies sector floor damage, secret discovery, and E1M8 ending (<c>P_PlayerInSpecialSector</c>).</summary>
    public void PlayerInSpecialSector(WorldPlayerSession player, EntMutIdx mo, int levelTime)
    {
        var sec = map.Sectors[mo.Sector];

        if (mo.Position.Z != sec.Metrics.FloorHeight)
            return;

        switch (sec.Metrics.Special)
        {
            case 5:
                if (player.Powers[(int)DoomPowerType.IronFeet] == 0 && (levelTime & 31) == 0)
                    damage.DamageMobj(mo, -1, -1, 10);
                break;
            case 7:
                if (player.Powers[(int)DoomPowerType.IronFeet] == 0 && (levelTime & 31) == 0)
                    damage.DamageMobj(mo, -1, -1, 5);
                break;
            case 16:
            case 4:
                if ((player.Powers[(int)DoomPowerType.IronFeet] == 0 || random.PRandom() < 5) && (levelTime & 31) == 0)
                    damage.DamageMobj(mo, -1, -1, 20);
                break;
            case 9:
                player.Data.Meta.SecretCount++;
                sec.Metrics.Special = 0;
                break;
            case 11:
                player.Data.Meta.Cheats &= ~DoomCheatFlags.GodMode;

                if ((levelTime & 31) == 0)
                    damage.DamageMobj(mo, -1, -1, 20);

                if (player.Data.Combat.Health <= 10)
                    ExitLevel(false);

                break;
        }
    }

    /// <summary>Teleports <paramref name="thing"/> to the teleport destination in a sector matching <paramref name="tag"/>.</summary>
    public bool DoTeleport(short tag, int side, EntMutIdx thing) => lineSpecials.DoTeleport(tag, side, thing);

    /// <summary>Requests normal or secret map exit (<c>G_ExitLevel</c> / <c>G_SecretExitLevel</c>).</summary>
    public void ExitLevel(bool secret) => lineSpecials.ExitLevel(secret);

    /// <summary>Serializes active repeatable switch button timers to <paramref name="w"/>.</summary>
    public void WriteButtons(BinaryWriter w) => switchButtons.WriteButtons(w);

    /// <summary>Restores active repeatable switch button timers from <paramref name="r"/>.</summary>
    public void ReadButtons(BinaryReader r) => switchButtons.ReadButtons(r);

    private bool UseTraverse(LevelIntercept hit)
    {
        if (!hit.IsLine)
            return true;

        ref readonly var line = ref map.Linedefs[hit.Index];

        if (line.Special == 0)
        {
            if (geom.LineOpening(hit.Index).OpenRange <= 0)
            {
                events.EmitSound(useActor.Slot, (useActor.Position.X, useActor.Position.Y), DoomSfxId.sfx_noway);
                return false;
            }

            return true;
        }

        var side = Fixed16.PointOnSide((useActor.Position.X, useActor.Position.Y), map.Vertexes[line.Geo.V1], line.Geo.Delta);
        UseSpecialLine(useActor, hit.Index, side);
        return false;
    }

    private void BuildAnimTables()
    {
        var tex = wadContent.Textures;

        foreach (var (isWall, start, end) in AnimDefs)
        {
            var s = isWall ? tex.FindTexture(start) : tex.TryFindFlat(start);
            var e = isWall ? tex.FindTexture(end) : tex.TryFindFlat(end);

            if (s > 0 && e > s)
                anims.Add(new(isWall, s, e - s + 1));
        }
    }

    private readonly record struct AnimRange(bool IsWall, int BaseIndex, int Count);
}

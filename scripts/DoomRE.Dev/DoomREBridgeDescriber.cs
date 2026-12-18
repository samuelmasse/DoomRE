namespace DoomRE;

/// <summary>Enriches DOOM <see cref="LevelScope"/> mobj and sector-thinker Ents with labels, vitals, states, and relevance.</summary>
public class DoomREBridgeDescriber(DoomREBridgeLookup lookup) : IBridgeEntDescriber, IBridgeEntClassifier
{
    /// <inheritdoc />
    public bool TryClassify(InjectorScope scope, Ent ent, out BridgeEntClassification classification)
    {
        if (scope is not LevelScope level)
        {
            classification = default;
            return false;
        }

        if (ent.HasIsSectorThinker && ent.IsSectorThinker)
        {
            var kind = ent.HasSectorThinker ? ent.SectorThinker.Kind : default;
            var isLight = kind is LevelSectorThinkerKind.LightFlash or LevelSectorThinkerKind.Strobe
                or LevelSectorThinkerKind.Glow or LevelSectorThinkerKind.FireFlicker;
            classification = new(isLight ? "light" : "machine", isLight ? 460 : 540);
            return true;
        }

        if (!ent.HasIsMobj || !ent.IsMobj)
        {
            classification = default;
            return false;
        }

        classification = ClassifyMobj(level, ent);
        return true;
    }

    /// <inheritdoc />
    public bool TryDescribe(InjectorScope scope, Ent ent, out BridgeEntDescription description)
    {
        if (scope is not LevelScope level)
        {
            description = default;
            return false;
        }

        if (ent.HasIsSectorThinker && ent.IsSectorThinker)
        {
            description = DescribeSectorThinker(ent);
            return true;
        }

        if (!ent.HasIsMobj || !ent.IsMobj)
        {
            description = default;
            return false;
        }

        description = DescribeMobj(level, ent);
        return true;
    }

    private BridgeEntClassification ClassifyMobj(LevelScope level, Ent ent)
    {
        if (ent.HasPlayerIndex && ent.PlayerIndex >= 0)
        {
            var world = lookup.FindAncestorScope<WorldScope>(level);
            var session = world != null ? lookup.FindService<WorldSession>(world) : null;
            var isConsole = session != null && ent.PlayerIndex == session.State.Totals.ConsolePlayer;
            return new(isConsole ? "player" : "ally", isConsole ? 1000 : 950);
        }

        var type = ent.HasMobjType ? ent.MobjType : default;
        var flags = ent.HasFlags ? ent.Flags : DoomMobjFlags.None;
        var sprite = ent.HasSprite ? ent.Sprite : default;
        var dead = (flags & DoomMobjFlags.Corpse) != 0 || (ent.HasHealth && ent.Health <= 0);

        if (lookup.IsBossType(type))
            return new("enemy", dead ? 440 : 920);

        if ((flags & DoomMobjFlags.CountKill) != 0 || type == DoomMobjType.MT_SKULL)
            return new("enemy", dead ? 410 : 860);

        if ((flags & DoomMobjFlags.Missile) != 0 || type == DoomMobjType.MT_FIRE)
            return new("item", 760);

        if ((flags & DoomMobjFlags.Special) != 0 || (flags & DoomMobjFlags.CountItem) != 0)
        {
            if (lookup.IsKeySprite(sprite))
                return new("item", 740);

            if (lookup.IsWeaponSprite(sprite) || lookup.IsPowerupSprite(sprite))
                return new("item", 700);

            return new("item", 650);
        }

        if (type == DoomMobjType.MT_BARREL)
            return new("machine", dead ? 250 : 580);

        if (type is DoomMobjType.MT_TELEPORTMAN or DoomMobjType.MT_BOSSTARGET)
            return new("machine", 510);

        if (lookup.IsLightSprite(sprite))
            return new("light", 340);

        return new("prop", (flags & DoomMobjFlags.Solid) != 0 ? 180 : 110);
    }

    private BridgeEntDescription DescribeMobj(LevelScope level, Ent ent)
    {
        if (ent.HasPlayerIndex && ent.PlayerIndex >= 0)
            return DescribePlayer(level, ent);

        var type = ent.HasMobjType ? ent.MobjType : default;
        var flags = ent.HasFlags ? ent.Flags : DoomMobjFlags.None;
        var sprite = ent.HasSprite ? ent.Sprite : default;
        var cls = ClassifyMobj(level, ent);
        var label = lookup.FormatMobjName(type, sprite);
        var kind = ResolveMobjKind(type, flags, sprite);

        List<string> parts = [];
        var dead = (flags & DoomMobjFlags.Corpse) != 0 || (ent.HasHealth && ent.Health <= 0);

        if (kind is "Boss" or "Monster" or "Hazard")
        {
            if (dead)
                parts.Add("DEAD");
            else if (ent.HasHealth)
            {
                var maxHp = DoomInfoCatalog.GetMobjInfo(type).SpawnHealth;
                parts.Add(maxHp > 0 ? $"HP {ent.Health}/{maxHp}" : $"HP {ent.Health}");
            }

            if ((flags & DoomMobjFlags.Ambush) != 0)
                parts.Add("Ambush");

            if (!dead && ent.HasTargetSlot && ent.TargetSlot >= 0)
                parts.Add($"tgt #{ent.TargetSlot}");
        }

        if (ent.HasState && kind is "Boss" or "Monster" or "Projectile")
            parts.Add(FormatStateName(ent.State));

        if (ent.HasSector && ent.Sector >= 0)
            parts.Add($"Sec {ent.Sector}");

        return new(label, kind, JoinParts(parts), cls.Category, cls.Relevance);
    }

    private BridgeEntDescription DescribePlayer(LevelScope level, Ent ent)
    {
        var idx = ent.PlayerIndex;
        var world = lookup.FindAncestorScope<WorldScope>(level);
        var session = world != null ? lookup.FindService<WorldSession>(world) : null;
        var isConsole = session != null && idx == session.State.Totals.ConsolePlayer;
        var label = isConsole ? $"Doomguy (P{idx + 1})" : $"Player {idx + 1}";
        List<string> parts = [];

        if (session != null && (uint)idx < WorldSession.MaxPlayers)
        {
            var p = session.Players[idx];
            var combat = p.Data.Combat;

            if (combat.LifeState == DoomPlayerState.Dead)
                parts.Add("DEAD");
            else
            {
                parts.Add($"HP {combat.Health}");

                if (combat.ArmorPoints > 0)
                    parts.Add($"Armor {combat.ArmorPoints}");
            }

            parts.Add(combat.ReadyWeapon.ToString());

            if ((p.Data.Meta.Cheats & DoomCheatFlags.GodMode) != 0)
                parts.Add("GOD");

            if ((p.Data.Meta.Cheats & DoomCheatFlags.NoClip) != 0)
                parts.Add("NOCLIP");
        }
        else if (ent.HasHealth)
            parts.Add($"HP {ent.Health}");

        if (ent.HasSector && ent.Sector >= 0)
            parts.Add($"Sec {ent.Sector}");

        return new(label, "Player", JoinParts(parts), isConsole ? "player" : "ally", isConsole ? 1000 : 950);
    }

    private BridgeEntDescription DescribeSectorThinker(Ent ent)
    {
        var data = ent.HasSectorThinker ? ent.SectorThinker : default;
        var kind = data.Kind;
        var isLight = kind is LevelSectorThinkerKind.LightFlash or LevelSectorThinkerKind.Strobe
            or LevelSectorThinkerKind.Glow or LevelSectorThinkerKind.FireFlicker;
        var label = $"{kind} (Sec {data.SectorIndex})";
        List<string> parts = [];

        if (data.Direction != 0)
            parts.Add(data.Direction > 0 ? "up" : "down");

        if (data.Speed != 0)
            parts.Add($"spd {data.Speed * DoomREBridgeLookup.InvFracUnit:0.#}");

        if (data.TargetHeight != 0 && !isLight)
            parts.Add($"tgt {data.TargetHeight * DoomREBridgeLookup.InvFracUnit:0.#}");

        if (data.Counter > 0)
            parts.Add($"cnt {data.Counter}");

        return new(label, "SectorThinker", JoinParts(parts), isLight ? "light" : "machine", isLight ? 460 : 540);
    }

    private string ResolveMobjKind(DoomMobjType type, DoomMobjFlags flags, DoomSpriteId sprite)
    {
        if (lookup.IsBossType(type))
            return "Boss";

        if ((flags & DoomMobjFlags.CountKill) != 0 || type == DoomMobjType.MT_SKULL)
            return "Monster";

        if ((flags & DoomMobjFlags.Missile) != 0 || type == DoomMobjType.MT_FIRE)
            return "Projectile";

        if ((flags & DoomMobjFlags.Special) != 0 || (flags & DoomMobjFlags.CountItem) != 0)
        {
            if (lookup.IsKeySprite(sprite))
                return "Key";

            if (lookup.IsWeaponSprite(sprite))
                return "Weapon";

            return lookup.IsPowerupSprite(sprite) ? "Powerup" : "Pickup";
        }

        if (type == DoomMobjType.MT_BARREL)
            return "Hazard";

        if (type is DoomMobjType.MT_TELEPORTMAN or DoomMobjType.MT_BOSSTARGET)
            return "Marker";

        return lookup.IsLightSprite(sprite) ? "Light" : "Scenery";
    }

    private string FormatStateName(DoomStateId state)
    {
        var name = state.ToString();
        return name.StartsWith("S_", StringComparison.Ordinal) ? name[2..] : name;
    }

    private string? JoinParts(List<string> parts) => parts.Count == 0 ? null : string.Join(" · ", parts);
}

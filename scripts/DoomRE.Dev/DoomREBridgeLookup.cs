namespace DoomRE;

/// <summary>Scope lookup, DOOM unit conversion, display naming, and JSON helpers shared by DoomRE Bridge providers.</summary>
public class DoomREBridgeLookup(InjectorScopeGraph graph)
{
    public const float InvFracUnit = 1f / Fixed16.FracUnit;
    public const float BamToRadians = (float)(Math.PI * 2.0 / 4294967296.0);
    public const float BamToDegrees = (float)(360.0 / 4294967296.0);

    /// <summary>Finds the most recently created active scope matching <typeparamref name="TScope"/>.</summary>
    public TScope? FindActiveScope<TScope>() where TScope : InjectorScope
    {
        var snap = graph.Snapshot(false);

        for (var i = snap.Nodes.Length - 1; i >= 0; i--)
        {
            if (graph.TryGetActiveScope(snap.Nodes[i].Id, out var scope) && scope is TScope match)
                return match;
        }

        return null;
    }

    /// <summary>Finds the nearest active ancestor scope (or self) matching <typeparamref name="TParent"/>.</summary>
    public TParent? FindAncestorScope<TParent>(InjectorScope scope) where TParent : InjectorScope
    {
        if (scope is TParent self)
            return self;

        var snap = graph.Snapshot(false);
        var current = FindScopeId(snap, scope);

        while (current != null)
        {
            var node = FindNode(snap, current.Value);

            if (node?.ParentId == null)
                return null;

            current = node.ParentId;

            if (graph.TryGetActiveScope(current.Value, out var ancestor) && ancestor is TParent match)
                return match;
        }

        return null;
    }

    /// <summary>Finds a live service instance of type <typeparamref name="T"/> inside <paramref name="scope"/>.</summary>
    public T? FindService<T>(InjectorScope scope) where T : class =>
        FindService<T>(scope.SnapshotInstances());

    /// <summary>Finds a live service instance of type <typeparamref name="T"/> inside <paramref name="instances"/>.</summary>
    public T? FindService<T>(ReadOnlySpan<InjectorScopeInstance> instances) where T : class
    {
        for (var i = 0; i < instances.Length; i++)
        {
            if (instances[i].Instance is T match)
                return match;
        }

        return null;
    }

    /// <summary>Finds a boxed value-type instance of <typeparamref name="T"/> registered inside <paramref name="instances"/>.</summary>
    public bool TryFindValue<T>(ReadOnlySpan<InjectorScopeInstance> instances, out T value) where T : struct
    {
        for (var i = 0; i < instances.Length; i++)
        {
            if (instances[i].Instance is T match)
            {
                value = match;
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>Resolves the active console player session and mobj Ent for <paramref name="level"/>, if alive.</summary>
    public bool TryGetConsolePlayer(
        LevelScope level,
        out WorldSession session,
        out WorldPlayerSession player,
        out EntMutIdx mobj)
    {
        var world = FindAncestorScope<WorldScope>(level);
        var foundSession = world != null ? FindService<WorldSession>(world) : null;
        var thinkers = FindService<LevelThinkerOrder>(level);

        if (foundSession == null || thinkers == null)
        {
            session = null!;
            player = null!;
            mobj = default;
            return false;
        }

        var idx = foundSession.State.Totals.ConsolePlayer;
        var candidate = foundSession.Players[idx];

        if (!thinkers.TryGet(candidate.Data.MobjSlot, out mobj))
        {
            session = foundSession;
            player = candidate;
            return false;
        }

        session = foundSession;
        player = candidate;
        return true;
    }

    /// <summary>Converts 16.16 fixed-point coordinates to DOOM map-unit floating-point coordinates.</summary>
    public Vec3 ToWorldPos(Vec3i fixedPos) =>
        new(fixedPos.X * InvFracUnit, fixedPos.Y * InvFracUnit, fixedPos.Z * InvFracUnit);

    /// <summary>Converts a 32-bit DOOM binary angle to a Z-up unit XY forward vector.</summary>
    public Vec3 BamToForward(uint bam)
    {
        var rad = bam * BamToRadians;
        return new(MathF.Cos(rad), MathF.Sin(rad), 0f);
    }

    /// <summary>Formats fixed-point map coordinates in human-readable DOOM map units.</summary>
    public string FormatFixedPos(Vec3i fixedPos) => string.Create(
        CultureInfo.InvariantCulture,
        $"({fixedPos.X * InvFracUnit:0.#}, {fixedPos.Y * InvFracUnit:0.#}, {fixedPos.Z * InvFracUnit:0.#})");

    /// <summary>Returns a friendly DOOM display name for <paramref name="type"/> and optional <paramref name="sprite"/>.</summary>
    public string FormatMobjName(DoomMobjType type, DoomSpriteId sprite)
    {
        var byType = FormatKnownMobjType(type);

        if (byType != null)
            return byType;

        var bySprite = FormatPickupSprite(sprite);
        return bySprite ?? FormatEnumFallback(type.ToString());
    }

    /// <summary>Returns whether <paramref name="type"/> is an iconic DOOM boss actor.</summary>
    public bool IsBossType(DoomMobjType type) =>
        type is DoomMobjType.MT_CYBORG or DoomMobjType.MT_SPIDER or DoomMobjType.MT_BOSSBRAIN or DoomMobjType.MT_BOSSSPIT;

    /// <summary>Returns whether <paramref name="sprite"/> represents a DOOM keycard or skull key.</summary>
    public bool IsKeySprite(DoomSpriteId sprite) => sprite is
        DoomSpriteId.SPR_BKEY or DoomSpriteId.SPR_YKEY or DoomSpriteId.SPR_RKEY or
        DoomSpriteId.SPR_BSKU or DoomSpriteId.SPR_YSKU or DoomSpriteId.SPR_RSKU;

    /// <summary>Returns whether <paramref name="sprite"/> represents a pickup weapon.</summary>
    public bool IsWeaponSprite(DoomSpriteId sprite) => sprite is
        DoomSpriteId.SPR_CSAW or DoomSpriteId.SPR_SHOT or DoomSpriteId.SPR_SGN2 or
        DoomSpriteId.SPR_MGUN or DoomSpriteId.SPR_LAUN or DoomSpriteId.SPR_PLAS or DoomSpriteId.SPR_BFUG;

    /// <summary>Returns whether <paramref name="sprite"/> represents a powerup sphere, berserk, suit, map, or visor.</summary>
    public bool IsPowerupSprite(DoomSpriteId sprite) => sprite is
        DoomSpriteId.SPR_SOUL or DoomSpriteId.SPR_MEGA or DoomSpriteId.SPR_PINV or
        DoomSpriteId.SPR_PSTR or DoomSpriteId.SPR_PINS or DoomSpriteId.SPR_SUIT or
        DoomSpriteId.SPR_PMAP or DoomSpriteId.SPR_PVIS;

    /// <summary>Returns whether <paramref name="sprite"/> represents a light-emitting torch, lamp, or candelabra.</summary>
    public bool IsLightSprite(DoomSpriteId sprite) => sprite is
        DoomSpriteId.SPR_TLMP or DoomSpriteId.SPR_TLP2 or DoomSpriteId.SPR_COLU or
        DoomSpriteId.SPR_CAND or DoomSpriteId.SPR_CBRA or DoomSpriteId.SPR_TBLU or
        DoomSpriteId.SPR_TGRN or DoomSpriteId.SPR_TRED or DoomSpriteId.SPR_SMBT or
        DoomSpriteId.SPR_SMGT or DoomSpriteId.SPR_SMRT or DoomSpriteId.SPR_FCAN;

    /// <summary>Reads an optional string property from a JSON object payload.</summary>
    public string? GetString(JsonElement args, string key) =>
        args.ValueKind == JsonValueKind.Object && args.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;

    /// <summary>Reads an optional integer property from a JSON object payload.</summary>
    public bool TryGetInt(JsonElement args, string key, out int value)
    {
        value = 0;
        return args.ValueKind == JsonValueKind.Object && args.TryGetProperty(key, out var p)
            && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out value);
    }

    /// <summary>Reads an optional finite float property from a JSON object payload.</summary>
    public bool TryGetFloat(JsonElement args, string key, out float value)
    {
        value = 0;
        return args.ValueKind == JsonValueKind.Object && args.TryGetProperty(key, out var p)
            && p.ValueKind == JsonValueKind.Number && p.TryGetSingle(out value) && float.IsFinite(value);
    }

    /// <summary>Reads an optional boolean property from a JSON object payload.</summary>
    public bool TryGetBool(JsonElement args, string key, out bool value)
    {
        value = false;

        if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(key, out var p))
            return false;

        if (p.ValueKind == JsonValueKind.True)
        {
            value = true;
            return true;
        }

        if (p.ValueKind == JsonValueKind.False)
            return true;

        return false;
    }

    private string? FormatKnownMobjType(DoomMobjType type) => type switch
    {
        DoomMobjType.MT_PLAYER => "Doomguy",
        DoomMobjType.MT_POSSESSED => "Zombieman",
        DoomMobjType.MT_SHOTGUY => "Shotgun Guy",
        DoomMobjType.MT_CHAINGUY => "Heavy Weapon Dude",
        DoomMobjType.MT_TROOP => "Imp",
        DoomMobjType.MT_SERGEANT => "Demon",
        DoomMobjType.MT_SHADOWS => "Spectre",
        DoomMobjType.MT_SKULL => "Lost Soul",
        DoomMobjType.MT_HEAD => "Cacodemon",
        DoomMobjType.MT_KNIGHT => "Hell Knight",
        DoomMobjType.MT_BRUISER => "Baron of Hell",
        DoomMobjType.MT_BABY => "Arachnotron",
        DoomMobjType.MT_PAIN => "Pain Elemental",
        DoomMobjType.MT_UNDEAD => "Revenant",
        DoomMobjType.MT_FATSO => "Mancubus",
        DoomMobjType.MT_VILE => "Arch-Vile",
        DoomMobjType.MT_CYBORG => "Cyberdemon",
        DoomMobjType.MT_SPIDER => "Spider Mastermind",
        DoomMobjType.MT_WOLFSS => "Wolfenstein SS",
        DoomMobjType.MT_KEEN => "Commander Keen",
        DoomMobjType.MT_BOSSBRAIN => "Icon of Sin",
        DoomMobjType.MT_BOSSSPIT => "Boss Spitter",
        DoomMobjType.MT_BOSSTARGET => "Spawn Spot",
        DoomMobjType.MT_SPAWNSHOT => "Spawn Cube",
        DoomMobjType.MT_SPAWNFIRE => "Spawn Fire",
        DoomMobjType.MT_BARREL => "Explosive Barrel",
        DoomMobjType.MT_TROOPSHOT => "Imp Fireball",
        DoomMobjType.MT_HEADSHOT => "Caco Fireball",
        DoomMobjType.MT_BRUISERSHOT => "Baron Plasma",
        DoomMobjType.MT_FATSHOT => "Mancubus Fireball",
        DoomMobjType.MT_TRACER => "Revenant Missile",
        DoomMobjType.MT_ARACHPLAZ => "Arachnotron Plasma",
        DoomMobjType.MT_ROCKET => "Rocket",
        DoomMobjType.MT_PLASMA => "Plasma Ball",
        DoomMobjType.MT_BFG => "BFG Ball",
        DoomMobjType.MT_FIRE => "Arch-Vile Fire",
        DoomMobjType.MT_TELEPORTMAN => "Teleport Dest",
        DoomMobjType.MT_TFOG => "Teleport Fog",
        DoomMobjType.MT_IFOG => "Item Fog",
        DoomMobjType.MT_PUFF => "Bullet Puff",
        DoomMobjType.MT_BLOOD => "Blood",
        DoomMobjType.MT_SMOKE => "Rocket Smoke",
        DoomMobjType.MT_EXTRABFG => "BFG Flash",
        _ => null,
    };

    private string? FormatPickupSprite(DoomSpriteId sprite) => sprite switch
    {
        DoomSpriteId.SPR_ARM1 => "Green Armor",
        DoomSpriteId.SPR_ARM2 => "MegaArmor",
        DoomSpriteId.SPR_BON1 => "Health Bonus",
        DoomSpriteId.SPR_BON2 => "Armor Bonus",
        DoomSpriteId.SPR_SOUL => "Soul Sphere",
        DoomSpriteId.SPR_MEGA => "Megasphere",
        DoomSpriteId.SPR_STIM => "Stimpack",
        DoomSpriteId.SPR_MEDI => "Medikit",
        DoomSpriteId.SPR_BKEY => "Blue Keycard",
        DoomSpriteId.SPR_YKEY => "Yellow Keycard",
        DoomSpriteId.SPR_RKEY => "Red Keycard",
        DoomSpriteId.SPR_BSKU => "Blue Skull Key",
        DoomSpriteId.SPR_YSKU => "Yellow Skull Key",
        DoomSpriteId.SPR_RSKU => "Red Skull Key",
        DoomSpriteId.SPR_PINV => "Invulnerability",
        DoomSpriteId.SPR_PSTR => "Berserk Pack",
        DoomSpriteId.SPR_PINS => "Partial Invisibility",
        DoomSpriteId.SPR_SUIT => "Radiation Suit",
        DoomSpriteId.SPR_PMAP => "Computer Area Map",
        DoomSpriteId.SPR_PVIS => "Light Amp Visor",
        DoomSpriteId.SPR_CLIP => "Ammo Clip",
        DoomSpriteId.SPR_AMMO => "Box of Bullets",
        DoomSpriteId.SPR_SHEL => "Shotgun Shells",
        DoomSpriteId.SPR_SBOX => "Box of Shells",
        DoomSpriteId.SPR_ROCK => "Rocket",
        DoomSpriteId.SPR_BROK => "Box of Rockets",
        DoomSpriteId.SPR_CELL => "Energy Cell",
        DoomSpriteId.SPR_CELP => "Energy Cell Pack",
        DoomSpriteId.SPR_BPAK => "Backpack",
        DoomSpriteId.SPR_CSAW => "Chainsaw",
        DoomSpriteId.SPR_SHOT => "Shotgun",
        DoomSpriteId.SPR_SGN2 => "Super Shotgun",
        DoomSpriteId.SPR_MGUN => "Chaingun",
        DoomSpriteId.SPR_LAUN => "Rocket Launcher",
        DoomSpriteId.SPR_PLAS => "Plasma Rifle",
        DoomSpriteId.SPR_BFUG => "BFG 9000",
        _ => null,
    };

    private string FormatEnumFallback(string raw) =>
        raw.StartsWith("MT_", StringComparison.Ordinal) ? raw[3..] : raw;

    private InjectorScopeId? FindScopeId(InjectorScopeGraphSnapshot snap, InjectorScope target)
    {
        for (var i = 0; i < snap.Nodes.Length; i++)
        {
            var id = snap.Nodes[i].Id;

            if (graph.TryGetActiveScope(id, out var candidate) && ReferenceEquals(candidate, target))
                return id;
        }

        return null;
    }

    private InjectorScopeGraphNodeSnapshot? FindNode(InjectorScopeGraphSnapshot snap, InjectorScopeId id)
    {
        for (var i = 0; i < snap.Nodes.Length; i++)
        {
            if (snap.Nodes[i].Id == id)
                return snap.Nodes[i];
        }

        return null;
    }
}

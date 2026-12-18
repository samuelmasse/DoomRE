namespace DoomRE;

/// <summary>Spawns and removes DOOM map objects (<c>P_SpawnMobj</c>, <c>P_SpawnMapThing</c>, <c>P_SpawnPlayer</c>).</summary>
[Level]
public class LevelMobjSpawner(
    AppWadContent wadContent,
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelThinkerOrder thinkers,
    LevelThingLinks links)
{
    public const int OnFloorZ = int.MinValue;
    public const int OnCeilingZ = int.MaxValue;
    private const ushort MtfEasy = 1;
    private const ushort MtfNormal = 2;
    private const ushort MtfHard = 4;
    private const ushort MtfAmbush = 8;
    private const ushort MtfNotSingle = 16;

    private readonly WadMapThing[] playerStarts = new WadMapThing[WorldSession.MaxPlayers];
    private readonly bool[] hasPlayerStart = new bool[WorldSession.MaxPlayers];
    private readonly List<WadMapThing> deathmatchStarts = [];

    /// <summary>Gets recorded deathmatch spawn spots for multiplayer and respawn.</summary>
    public List<WadMapThing> DeathmatchStarts => deathmatchStarts;

    /// <summary>Gets the recorded start spot for player slot 0..3.</summary>
    public bool TryGetPlayerStart(int playerIndex, out WadMapThing start)
    {
        if ((uint)playerIndex < WorldSession.MaxPlayers && hasPlayerStart[playerIndex])
        {
            start = playerStarts[playerIndex];
            return true;
        }

        start = default;
        return false;
    }

    /// <summary>Spawns all THINGS listed in the loaded map lump (<c>P_LoadThings</c>).</summary>
    public void SpawnAllMapThings()
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            var player = session.Players[i];

            if (session.PlayersInGame[i] && player.Data.Combat.LifeState == DoomPlayerState.Dead)
                player.Data.Combat.LifeState = DoomPlayerState.Reborn;

            player.Frags.Clear();
            player.Data.Meta.KillCount = 0;
            player.Data.Meta.ItemCount = 0;
            player.Data.Meta.SecretCount = 0;
        }

        session.State.Totals.TotalKills = 0;
        session.State.Totals.TotalItems = 0;
        session.State.Totals.TotalSecrets = 0;

        foreach (var sector in map.Sectors)
        {
            if (sector.Metrics.Special == 9)
                session.State.Totals.TotalSecrets++;
        }

        foreach (var thing in map.RawThings)
            SpawnMapThing(thing);

        if (session.State.Rules.Deathmatch != 0)
        {
            for (var i = 0; i < WorldSession.MaxPlayers; i++)
            {
                if (session.PlayersInGame[i])
                    SpawnDeathmatchPlayer(i);
            }
        }
    }

    /// <summary>Spawns player <paramref name="playerIndex"/> at a deathmatch start spot (<c>G_DeathMatchSpawnPlayer</c>).</summary>
    public void SpawnDeathmatchPlayer(int playerIndex)
    {
        if (deathmatchStarts.Count == 0)
        {
            if (TryGetPlayerStart(playerIndex, out var fallback))
                SpawnPlayer(playerIndex, fallback);

            return;
        }

        var chosen = deathmatchStarts[random.PRandom() % deathmatchStarts.Count];
        SpawnPlayer(playerIndex, chosen);
    }

    /// <summary>Spawns a single map object at <paramref name="position"/> and links it into the map.</summary>
    public EntMutIdx SpawnMobj(Vec3i position, DoomMobjType type)
    {
        var info = DoomInfoCatalog.GetMobjInfo(type);
        var state = DoomInfoCatalog.GetState(info.SpawnState);
        var (_, ent) = thinkers.Allocate();

        ent.MobjType = type;
        ent.Position = position;
        ent.Momentum = Vec3i.Zero;
        ent.Radius = info.Radius;
        ent.Height = info.Height;
        ent.Flags = info.Flags;
        ent.Health = info.SpawnHealth;
        ent.ReactionTime = session.State.Rules.Skill == DoomSkill.Nightmare ? 0 : info.ReactionTime;
        ent.LastLook = random.PRandom() % WorldSession.MaxPlayers;
        ent.State = info.SpawnState;
        ent.Tics = state.Tics;
        ent.Sprite = state.Sprite;
        ent.Frame = state.Frame;
        ent.TargetSlot = -1;
        ent.TracerSlot = -1;
        ent.PlayerIndex = -1;
        ent.BlockCell = -1;

        links.SetThingPosition(ent);
        var sector = map.Sectors[ent.Sector];
        ent.FloorZ = sector.Metrics.FloorHeight;
        ent.CeilingZ = sector.Metrics.CeilingHeight;

        var finalZ = position.Z == OnFloorZ ? ent.FloorZ
            : position.Z == OnCeilingZ ? ent.CeilingZ - ent.Height
            : position.Z;
        ent.Position = (position.X, position.Y, finalZ);
        ent.IsMobj = true;
        return ent;
    }

    /// <summary>Unlinks and lazily removes a map object (<c>P_RemoveMobj</c>).</summary>
    public void RemoveMobj(EntMutIdx ent)
    {
        links.UnsetThingPosition(ent);
        thinkers.MarkRemoved(ent.Slot);
    }

    /// <summary>Spawns one WAD THINGS entry honoring difficulty, multiplayer, and Doom II type filters.</summary>
    public void SpawnMapThing(WadMapThing thing)
    {
        if (thing.Type == 11)
        {
            deathmatchStarts.Add(thing);
            return;
        }

        if (thing.Type >= 1 && thing.Type <= 4)
        {
            var idx = thing.Type - 1;
            playerStarts[idx] = thing;
            hasPlayerStart[idx] = true;

            if (session.State.Rules.Deathmatch == 0 && session.PlayersInGame[idx])
                SpawnPlayer(idx, thing);

            return;
        }

        if (!session.State.Rules.IsNetGame && (thing.Options & MtfNotSingle) != 0)
            return;

        if (!MatchesSkillFilter(thing.Options))
            return;

        if (!DoomInfoCatalog.TryFindByDoomEdNum(thing.Type, out var mobjType))
            return;

        // Vanilla v1.9 fix: continue (not break) for Doom II actors in Doom 1 maps.
        if (wadContent.Identity.Mode != DoomGameMode.Commercial && IsDoom2OnlyThing(thing.Type))
            return;

        SpawnMapActor(thing, mobjType);
    }

    private void SpawnMapActor(WadMapThing thing, DoomMobjType mobjType)
    {
        var info = DoomInfoCatalog.GetMobjInfo(mobjType);

        if (session.State.Rules.Deathmatch != 0 && (info.Flags & DoomMobjFlags.NotDeathmatch) != 0)
            return;

        if (session.State.Rules.NoMonsters && mobjType != DoomMobjType.MT_SKULL
            && (info.Flags & DoomMobjFlags.CountKill) != 0)
            return;

        var z = (info.Flags & DoomMobjFlags.SpawnCeiling) != 0 ? OnCeilingZ : OnFloorZ;
        var pos = new Vec3i(Fixed16.FromInt(thing.Position.X), Fixed16.FromInt(thing.Position.Y), z);
        var ent = SpawnMobj(pos, mobjType);
        ent.SpawnPoint = thing;

        if (ent.Tics > 0)
            ent.Tics = 1 + (random.PRandom() % ent.Tics);

        if ((ent.Flags & DoomMobjFlags.CountKill) != 0)
            session.State.Totals.TotalKills++;

        if ((ent.Flags & DoomMobjFlags.CountItem) != 0)
            session.State.Totals.TotalItems++;

        ent.Angle = BamAngle.FromDegrees(thing.AngleDegrees);

        if ((thing.Options & MtfAmbush) != 0)
            ent.Flags |= DoomMobjFlags.Ambush;
    }

    /// <summary>Spawns player <paramref name="playerIndex"/> at <paramref name="start"/> (<c>P_SpawnPlayer</c>).</summary>
    public EntMutIdx SpawnPlayer(int playerIndex, WadMapThing start)
    {
        var player = session.Players[playerIndex];

        if (player.Data.Combat.LifeState == DoomPlayerState.Reborn)
            player.ResetReborn(playerIndex);

        var pos = new Vec3i(Fixed16.FromInt(start.Position.X), Fixed16.FromInt(start.Position.Y), OnFloorZ);
        var ent = SpawnMobj(pos, DoomMobjType.MT_PLAYER);

        if (playerIndex > 0)
            ent.Flags |= (DoomMobjFlags)((uint)playerIndex << 26);

        ent.Angle = BamAngle.FromDegrees(start.AngleDegrees);
        ent.PlayerIndex = playerIndex;
        ent.Health = player.Data.Combat.Health;
        player.Data.MobjSlot = ent.Slot;
        player.Data.Combat.LifeState = DoomPlayerState.Live;
        player.Data.Meta.Refire = 0;
        player.Data.Message = null;
        player.Data.View.DamageCount = 0;
        player.Data.View.BonusCount = 0;
        player.Data.View.ExtraLight = 0;
        player.Data.View.FixedColormap = 0;
        player.Data.View.ViewHeight = WorldPlayerSession.DefaultViewHeight;
        player.Data.View.ViewZ = ent.Position.Z + player.Data.View.ViewHeight;
        return ent;
    }

    private bool MatchesSkillFilter(ushort options)
    {
        var bit = session.State.Rules.Skill switch
        {
            DoomSkill.Baby or DoomSkill.Easy => MtfEasy,
            DoomSkill.Medium => MtfNormal,
            _ => MtfHard,
        };
        return (options & bit) != 0;
    }

    private static bool IsDoom2OnlyThing(short doomEdNum) => doomEdNum is
        68 or 64 or 88 or 89 or 69 or 67 or 71 or 65 or 66 or 84;
}

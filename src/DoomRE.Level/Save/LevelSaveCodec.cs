namespace DoomRE;

/// <summary>64-bit-safe binary serializer and deserializer for complete <see cref="LevelScope"/> simulation snapshots.</summary>
[Level]
public class LevelSaveCodec(
    WorldSession session,
    WorldRandom random,
    LevelMap map,
    LevelSaveThinkerCodec thinkerCodec,
    LevelSimulation simulation,
    LevelSectorSpecials specials,
    LevelInteraction interaction)
{
    /// <summary>Writes the complete world and level simulation state to <paramref name="writer"/>.</summary>
    public void Write(BinaryWriter writer, string description)
    {
        writer.Write(AppSavePaths.SaveMagic);
        writer.Write(AppSavePaths.SaveVersion);
        writer.Write(description);
        writer.Write((int)session.State.Rules.Skill);
        writer.Write(session.State.Episode);
        writer.Write(session.State.Map);
        writer.Write(simulation.LevelTime);
        writer.Write(session.State.Totals.GameTic);
        writer.Write(session.State.Totals.TotalKills);
        writer.Write(session.State.Totals.TotalItems);
        writer.Write(session.State.Totals.TotalSecrets);
        writer.Write(random.SimulationIndex);
        writer.Write(random.LocalIndex);
        WriteRules(writer);
        WritePlayers(writer);
        WriteMapState(writer);
        thinkerCodec.WriteThinkers(writer);
        specials.WriteButtons(writer);
        interaction.WriteRespawnQueue(writer);
    }

    /// <summary>Restores the complete world and level simulation state from <paramref name="reader"/>.</summary>
    public bool Read(BinaryReader reader)
    {
        if (reader.ReadUInt32() != AppSavePaths.SaveMagic || reader.ReadInt32() != AppSavePaths.SaveVersion)
            return false;

        reader.ReadString();
        session.State.Rules.Skill = (DoomSkill)reader.ReadInt32();
        session.State.Episode = reader.ReadInt32();
        session.State.Map = reader.ReadInt32();
        simulation.RestoreLevelTime(reader.ReadInt32());
        session.State.Totals.GameTic = reader.ReadInt32();
        session.State.Totals.TotalKills = reader.ReadInt32();
        session.State.Totals.TotalItems = reader.ReadInt32();
        session.State.Totals.TotalSecrets = reader.ReadInt32();
        random.Restore(reader.ReadInt32(), reader.ReadInt32());
        ReadRules(reader);
        ReadPlayers(reader);
        ReadMapState(reader);
        thinkerCodec.ReadThinkers(reader);
        specials.ReadButtons(reader);
        interaction.ReadRespawnQueue(reader);
        return true;
    }

    private void WriteRules(BinaryWriter w)
    {
        var r = session.State.Rules;
        w.Write(r.Deathmatch);
        w.Write(r.NoMonsters);
        w.Write(r.RespawnMonsters);
        w.Write(r.FastMonsters);
        w.Write(r.IsNetGame);
    }

    private void ReadRules(BinaryReader r)
    {
        session.State.Rules.Deathmatch = r.ReadInt32();
        session.State.Rules.NoMonsters = r.ReadBoolean();
        session.State.Rules.RespawnMonsters = r.ReadBoolean();
        session.State.Rules.FastMonsters = r.ReadBoolean();
        session.State.Rules.IsNetGame = r.ReadBoolean();
    }

    private void WritePlayers(BinaryWriter w)
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            w.Write(session.PlayersInGame[i]);
            var p = session.Players[i];
            w.Write(p.Data.MobjSlot);
            w.Write(p.Data.AttackerSlot);
            w.Write(p.Data.AttackerPos.X);
            w.Write(p.Data.AttackerPos.Y);
            WritePlayerView(w, p.Data.View);
            WritePlayerCombat(w, p.Data.Combat);
            WritePlayerMeta(w, p.Data.Meta);

            foreach (var v in p.Powers)
                w.Write(v);

            foreach (var v in p.Cards)
                w.Write(v);

            foreach (var v in p.Frags)
                w.Write(v);

            foreach (var v in p.WeaponsOwned)
                w.Write(v);

            foreach (var v in p.Ammo)
                w.Write(v);

            foreach (var v in p.MaxAmmo)
                w.Write(v);

            foreach (var psp in p.Psprites)
            {
                w.Write((int)psp.State);
                w.Write(psp.Tics);
                w.Write(psp.Offset.X);
                w.Write(psp.Offset.Y);
            }
        }
    }

    private void ReadPlayers(BinaryReader r)
    {
        for (var i = 0; i < WorldSession.MaxPlayers; i++)
        {
            session.PlayersInGame[i] = r.ReadBoolean();
            var p = session.Players[i];
            p.Data.MobjSlot = r.ReadInt32();
            p.Data.AttackerSlot = r.ReadInt32();
            p.Data.AttackerPos = (r.ReadInt32(), r.ReadInt32());
            p.Data.View = ReadPlayerView(r);
            p.Data.Combat = ReadPlayerCombat(r);
            p.Data.Meta = ReadPlayerMeta(r);

            for (var j = 0; j < p.Powers.Length; j++)
                p.Powers[j] = r.ReadInt32();

            for (var j = 0; j < p.Cards.Length; j++)
                p.Cards[j] = r.ReadBoolean();

            for (var j = 0; j < p.Frags.Length; j++)
                p.Frags[j] = r.ReadInt32();

            for (var j = 0; j < p.WeaponsOwned.Length; j++)
                p.WeaponsOwned[j] = r.ReadBoolean();

            for (var j = 0; j < p.Ammo.Length; j++)
                p.Ammo[j] = r.ReadInt32();

            for (var j = 0; j < p.MaxAmmo.Length; j++)
                p.MaxAmmo[j] = r.ReadInt32();

            for (var j = 0; j < p.Psprites.Length; j++)
                p.Psprites[j] = new()
                {
                    State = (DoomStateId)r.ReadInt32(),
                    Tics = r.ReadInt32(),
                    Offset = (r.ReadInt32(), r.ReadInt32()),
                };
        }
    }

    private void WriteMapState(BinaryWriter w)
    {
        w.Write(map.Sectors.Length);

        foreach (var sec in map.Sectors)
        {
            w.Write(sec.Metrics.FloorHeight);
            w.Write(sec.Metrics.CeilingHeight);
            w.Write(sec.Metrics.FloorPic);
            w.Write(sec.Metrics.CeilingPic);
            w.Write(sec.Metrics.LightLevel);
            w.Write(sec.Metrics.Special);
            w.Write(sec.Metrics.Tag);
            w.Write(sec.Audio.SpecialThinkerSlot);
            w.Write(sec.Audio.SoundTargetSlot);
        }

        w.Write(map.Linedefs.Length);

        for (var i = 0; i < map.Linedefs.Length; i++)
        {
            ref readonly var l = ref map.Linedefs[i];
            w.Write((ushort)l.Flags);
            w.Write(l.Special);
            w.Write(l.Tag);
        }

        w.Write(map.Sidedefs.Length);

        for (var i = 0; i < map.Sidedefs.Length; i++)
        {
            ref readonly var s = ref map.Sidedefs[i];
            w.Write(s.TextureOffset.X);
            w.Write(s.TextureOffset.Y);
            w.Write(s.TopTexture);
            w.Write(s.BottomTexture);
            w.Write(s.MidTexture);
        }
    }

    private void ReadMapState(BinaryReader r)
    {
        var secCount = r.ReadInt32();

        for (var i = 0; i < secCount && i < map.Sectors.Length; i++)
        {
            var sec = map.Sectors[i];
            sec.Metrics.FloorHeight = r.ReadInt32();
            sec.Metrics.CeilingHeight = r.ReadInt32();
            sec.Metrics.FloorPic = r.ReadInt32();
            sec.Metrics.CeilingPic = r.ReadInt32();
            sec.Metrics.LightLevel = r.ReadInt32();
            sec.Metrics.Special = r.ReadInt16();
            sec.Metrics.Tag = r.ReadInt16();
            sec.Audio.SpecialThinkerSlot = r.ReadInt32();
            sec.Audio.SoundTargetSlot = r.ReadInt32();
        }

        var lineCount = r.ReadInt32();

        for (var i = 0; i < lineCount && i < map.Linedefs.Length; i++)
        {
            ref var l = ref map.Linedefs[i];
            l.Flags = (DoomLineFlags)r.ReadUInt16();
            l.Special = r.ReadInt16();
            l.Tag = r.ReadInt16();
        }

        var sideCount = r.ReadInt32();

        for (var i = 0; i < sideCount && i < map.Sidedefs.Length; i++)
        {
            ref var s = ref map.Sidedefs[i];
            s.TextureOffset = (r.ReadInt32(), r.ReadInt32());
            s.TopTexture = r.ReadInt32();
            s.BottomTexture = r.ReadInt32();
            s.MidTexture = r.ReadInt32();
        }
    }

    private static void WritePlayerView(BinaryWriter w, PlayerViewState v)
    {
        w.Write(v.ViewZ);
        w.Write(v.ViewHeight);
        w.Write(v.DeltaViewHeight);
        w.Write(v.Bob);
        w.Write(v.DamageCount);
        w.Write(v.BonusCount);
        w.Write(v.ExtraLight);
        w.Write(v.FixedColormap);
    }

    private static PlayerViewState ReadPlayerView(BinaryReader r) => new()
    {
        ViewZ = r.ReadInt32(),
        ViewHeight = r.ReadInt32(),
        DeltaViewHeight = r.ReadInt32(),
        Bob = r.ReadInt32(),
        DamageCount = r.ReadInt32(),
        BonusCount = r.ReadInt32(),
        ExtraLight = r.ReadInt32(),
        FixedColormap = r.ReadInt32(),
    };

    private static void WritePlayerCombat(BinaryWriter w, PlayerCombatState c)
    {
        w.Write((int)c.LifeState);
        w.Write(c.Health);
        w.Write(c.ArmorPoints);
        w.Write(c.ArmorType);
        w.Write((int)c.ReadyWeapon);
        w.Write((int)c.PendingWeapon);
        w.Write(c.AttackDown);
        w.Write(c.UseDown);
    }

    private static PlayerCombatState ReadPlayerCombat(BinaryReader r) => new()
    {
        LifeState = (DoomPlayerState)r.ReadInt32(),
        Health = r.ReadInt32(),
        ArmorPoints = r.ReadInt32(),
        ArmorType = r.ReadInt32(),
        ReadyWeapon = (DoomWeaponType)r.ReadInt32(),
        PendingWeapon = (DoomWeaponType)r.ReadInt32(),
        AttackDown = r.ReadBoolean(),
        UseDown = r.ReadBoolean(),
    };

    private static void WritePlayerMeta(BinaryWriter w, PlayerMetaState m)
    {
        w.Write(m.Backpack);
        w.Write((uint)m.Cheats);
        w.Write(m.Refire);
        w.Write(m.KillCount);
        w.Write(m.ItemCount);
        w.Write(m.SecretCount);
        w.Write(m.DidSecret);
    }

    private static PlayerMetaState ReadPlayerMeta(BinaryReader r) => new()
    {
        Backpack = r.ReadBoolean(),
        Cheats = (DoomCheatFlags)r.ReadUInt32(),
        Refire = r.ReadInt32(),
        KillCount = r.ReadInt32(),
        ItemCount = r.ReadInt32(),
        SecretCount = r.ReadInt32(),
        DidSecret = r.ReadBoolean(),
    };
}

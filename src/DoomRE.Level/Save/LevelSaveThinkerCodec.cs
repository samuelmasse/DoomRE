namespace DoomRE;

/// <summary>Serializes and restores live mobj and sector-thinker Ents for <see cref="LevelSaveCodec"/>.</summary>
[Level]
public class LevelSaveThinkerCodec(LevelThinkerOrder thinkers, LevelThingLinks links)
{
    /// <summary>Writes slot capacity and all live thinkers in deterministic execution order.</summary>
    public void WriteThinkers(BinaryWriter w)
    {
        w.Write(thinkers.SlotCapacity);
        var live = new List<int>(thinkers.ExecutionOrder.Count);

        foreach (var slot in thinkers.ExecutionOrder)
        {
            if (thinkers.TryGet(slot, out _))
                live.Add(slot);
        }

        w.Write(live.Count);

        foreach (var slot in live)
            WriteOneThinker(w, thinkers.Get(slot));
    }

    /// <summary>Clears existing links and restores all saved thinkers at their exact original slots.</summary>
    public void ReadThinkers(BinaryReader r)
    {
        var capacity = r.ReadInt32();
        var count = r.ReadInt32();
        links.ClearAll();
        thinkers.ResetForRestore(capacity);

        for (var i = 0; i < count; i++)
            ReadOneThinker(r);

        thinkers.RebuildFreeSlots();
    }

    private static void WriteOneThinker(BinaryWriter w, EntMutIdx e)
    {
        w.Write(e.Slot);
        w.Write(e.IsMobj);
        w.Write(e.IsSectorThinker);

        if (e.IsMobj)
            WriteMobjFields(w, e);

        if (e.IsSectorThinker)
            WriteSectorThinkerFields(w, e);
    }

    private static void WriteMobjFields(BinaryWriter w, EntMutIdx e)
    {
        w.Write((int)e.MobjType);
        w.Write(e.Position.X);
        w.Write(e.Position.Y);
        w.Write(e.Position.Z);
        w.Write(e.Momentum.X);
        w.Write(e.Momentum.Y);
        w.Write(e.Momentum.Z);
        w.Write(e.Angle);
        w.Write((int)e.Sprite);
        w.Write(e.Frame);
        w.Write(e.FloorZ);
        w.Write(e.CeilingZ);
        w.Write(e.Radius);
        w.Write(e.Height);
        w.Write((int)e.State);
        w.Write(e.Tics);
        w.Write((uint)e.Flags);
        w.Write(e.Health);
        w.Write(e.MoveDir);
        w.Write(e.MoveCount);
        w.Write(e.ReactionTime);
        w.Write(e.Threshold);
        w.Write(e.TargetSlot);
        w.Write(e.TracerSlot);
        w.Write(e.PlayerIndex);
        w.Write(e.LastLook);
        w.Write(e.SpawnPoint.Position.X);
        w.Write(e.SpawnPoint.Position.Y);
        w.Write(e.SpawnPoint.AngleDegrees);
        w.Write(e.SpawnPoint.Type);
        w.Write(e.SpawnPoint.Options);
    }

    private static void WriteSectorThinkerFields(BinaryWriter w, EntMutIdx e)
    {
        var st = e.SectorThinker;
        var aux = e.SectorAux;
        w.Write((byte)st.Kind);
        w.Write(st.SectorIndex);
        w.Write(st.SubType);
        w.Write(st.Direction);
        w.Write(st.Speed);
        w.Write(st.TargetHeight);
        w.Write(st.SecondaryHeight);
        w.Write(st.Counter);
        w.Write(aux.WaitTics);
        w.Write(aux.MinValue);
        w.Write(aux.MaxValue);
        w.Write(aux.NewFlat);
        w.Write(aux.NewSpecial);
        w.Write(aux.Tag);
        w.Write(aux.Crush);
        w.Write(aux.OldDirection);
    }

    private void ReadOneThinker(BinaryReader r)
    {
        var slot = r.ReadInt32();
        var isMobj = r.ReadBoolean();
        var isSec = r.ReadBoolean();
        var e = thinkers.AllocateExactSlot(slot);
        e.IsMobj = isMobj;
        e.IsSectorThinker = isSec;

        if (isMobj)
            ReadMobjFields(r, e);

        if (isSec)
            ReadSectorThinkerFields(r, e);
    }

    private void ReadMobjFields(BinaryReader r, EntMutIdx e)
    {
        e.MobjType = (DoomMobjType)r.ReadInt32();
        e.Position = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        e.Momentum = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        e.Angle = r.ReadUInt32();
        e.Sprite = (DoomSpriteId)r.ReadInt32();
        e.Frame = r.ReadInt32();
        e.FloorZ = r.ReadInt32();
        e.CeilingZ = r.ReadInt32();
        e.Radius = r.ReadInt32();
        e.Height = r.ReadInt32();
        e.State = (DoomStateId)r.ReadInt32();
        e.Tics = r.ReadInt32();
        e.Flags = (DoomMobjFlags)r.ReadUInt32();
        e.Health = r.ReadInt32();
        e.MoveDir = r.ReadInt32();
        e.MoveCount = r.ReadInt32();
        e.ReactionTime = r.ReadInt32();
        e.Threshold = r.ReadInt32();
        e.TargetSlot = r.ReadInt32();
        e.TracerSlot = r.ReadInt32();
        e.PlayerIndex = r.ReadInt32();
        e.LastLook = r.ReadInt32();
        e.SpawnPoint = new((r.ReadInt32(), r.ReadInt32()), r.ReadInt16(), r.ReadInt16(), r.ReadUInt16());
        e.BlockCell = -1;
        links.SetThingPosition(e);
    }

    private static void ReadSectorThinkerFields(BinaryReader r, EntMutIdx e)
    {
        e.SectorThinker = new()
        {
            Kind = (LevelSectorThinkerKind)r.ReadByte(),
            SectorIndex = r.ReadInt32(),
            SubType = r.ReadInt32(),
            Direction = r.ReadInt32(),
            Speed = r.ReadInt32(),
            TargetHeight = r.ReadInt32(),
            SecondaryHeight = r.ReadInt32(),
            Counter = r.ReadInt32(),
        };
        e.SectorAux = new()
        {
            WaitTics = r.ReadInt32(),
            MinValue = r.ReadInt32(),
            MaxValue = r.ReadInt32(),
            NewFlat = r.ReadInt32(),
            NewSpecial = r.ReadInt16(),
            Tag = r.ReadInt16(),
            Crush = r.ReadBoolean(),
            OldDirection = r.ReadInt32(),
        };
    }
}

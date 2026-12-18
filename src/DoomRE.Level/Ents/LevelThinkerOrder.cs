namespace DoomRE;

/// <summary>
/// Maintains DOOM's exact insertion-order thinker queue and dense integer slot table over <see cref="LevelEntArena"/>.
/// Supports lazy removal during <c>P_RunThinkers</c> for demo and lockstep determinism.
/// </summary>
[Level]
public class LevelThinkerOrder(LevelEntArena arena)
{
    private readonly List<EntPtrIdx> slots = [];
    private readonly List<int> freeSlots = [];
    private readonly List<int> executionOrder = [];
    private readonly List<int> pendingRemove = [];

    /// <summary>Gets the current thinker execution sequence of active slot indices.</summary>
    public List<int> ExecutionOrder => executionOrder;
    /// <summary>Gets the high-water slot count.</summary>
    public int SlotCapacity => slots.Count;

    /// <summary>Allocates a new thinker Ent, assigns a stable slot ID, and appends it to execution order.</summary>
    public (int Slot, EntMutIdx Ent) Allocate()
    {
        var ptr = arena.Alloc();
        int slot;

        if (freeSlots.Count > 0)
        {
            slot = freeSlots[^1];
            freeSlots.RemoveAt(freeSlots.Count - 1);
            slots[slot] = ptr;
        }
        else
        {
            slot = slots.Count;
            slots.Add(ptr);
        }

        EntMutIdx mut = ptr;
        mut.Slot = slot;
        mut.IsRemoved = false;
        executionOrder.Add(slot);
        return (slot, mut);
    }

    /// <summary>Returns true if <paramref name="slot"/> refers to a live, non-removed thinker Ent.</summary>
    public bool TryGet(int slot, out EntMutIdx ent)
    {
        if ((uint)slot < (uint)slots.Count)
        {
            var ptr = slots[slot];

            if (ptr.IsAlive)
            {
                ent = ptr;

                if (!ent.IsRemoved)
                    return true;
            }
        }

        ent = default;
        return false;
    }

    /// <summary>Returns the live thinker Ent for <paramref name="slot"/>.</summary>
    public EntMutIdx Get(int slot) => slots[slot];

    /// <summary>Disposes all active thinkers and clears slot/order tables before restoring a savegame.</summary>
    public void ResetForRestore(int slotCapacity)
    {
        for (var i = 0; i < slots.Count; i++)
        {
            if (slots[i].IsAlive)
                slots[i].Dispose();
        }

        slots.Clear();
        freeSlots.Clear();
        executionOrder.Clear();
        pendingRemove.Clear();

        for (var i = 0; i < slotCapacity; i++)
            slots.Add(default);
    }

    /// <summary>Allocates a thinker Ent at exact <paramref name="slot"/> and appends it to execution order.</summary>
    public EntMutIdx AllocateExactSlot(int slot)
    {
        while (slots.Count <= slot)
            slots.Add(default);

        var ptr = arena.Alloc();
        slots[slot] = ptr;
        EntMutIdx mut = ptr;
        mut.Slot = slot;
        mut.IsRemoved = false;
        executionOrder.Add(slot);
        return mut;
    }

    /// <summary>Rebuilds the free-slot stack after restoring all active thinkers.</summary>
    public void RebuildFreeSlots()
    {
        freeSlots.Clear();

        for (var i = 0; i < slots.Count; i++)
        {
            if (!slots[i].IsAlive)
                freeSlots.Add(i);
        }
    }

    /// <summary>Marks <paramref name="slot"/> for lazy unlinking and disposal on its next thinker pass.</summary>
    public void MarkRemoved(int slot)
    {
        if (!TryGet(slot, out var ent))
            return;

        ent.IsRemoved = true;
        ent.IsMobj = false;
        ent.IsSectorThinker = false;
    }

    /// <summary>Walks all thinkers in insertion order, lazily disposing removed entries and invoking <paramref name="step"/>.</summary>
    public void RunPass(Action<int, EntMutIdx> step)
    {
        var writeIdx = 0;

        for (var i = 0; i < executionOrder.Count; i++)
        {
            var slot = executionOrder[i];
            var ptr = slots[slot];

            if (!ptr.IsAlive)
                continue;

            EntMutIdx mut = ptr;

            if (mut.IsRemoved)
            {
                ptr.Dispose();
                slots[slot] = default;
                freeSlots.Add(slot);
                continue;
            }

            executionOrder[writeIdx++] = slot;
            step(slot, mut);
        }

        if (writeIdx < executionOrder.Count)
            executionOrder.RemoveRange(writeIdx, executionOrder.Count - writeIdx);

        pendingRemove.Clear();
    }
}

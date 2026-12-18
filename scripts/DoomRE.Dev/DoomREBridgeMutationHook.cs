namespace DoomRE;

/// <summary>Synchronizes DOOM sector/blockmap links, player vitals, and state sprites after live AlvorBridge mutations.</summary>
public class DoomREBridgeMutationHook(DoomREBridgeLookup lookup) : IBridgeEntMutationHook
{
    /// <inheritdoc />
    public void OnEntMutated(InjectorScope scope, Ent ent, string componentName)
    {
        if (scope is not LevelScope level || !ent.IsAlive || !ent.HasSlot)
            return;

        var thinkers = lookup.FindService<LevelThinkerOrder>(level);

        if (thinkers == null || !thinkers.TryGet(ent.Slot, out var mo))
            return;

        if (!mo.IsMobj)
            return;

        if (EndsWithToken(componentName, "IsRemoved") && mo.IsRemoved)
        {
            lookup.FindService<LevelThingLinks>(level)?.UnsetThingPosition(mo);
            return;
        }

        if (EndsWithToken(componentName, "Position") || EndsWithToken(componentName, "Flags"))
        {
            RelinkPosition(level, mo);
            return;
        }

        if (EndsWithToken(componentName, "Health"))
        {
            SyncPlayerHealth(level, mo);
            return;
        }

        if (EndsWithToken(componentName, "State"))
            SyncStateVisuals(mo);
    }

    private void RelinkPosition(LevelScope level, EntMutIdx mo)
    {
        var links = lookup.FindService<LevelThingLinks>(level);
        var map = lookup.FindService<LevelMap>(level);

        if (links == null || map == null)
            return;

        links.UnsetThingPosition(mo);
        links.SetThingPosition(mo);

        if ((uint)mo.Sector < (uint)map.Sectors.Length)
        {
            var sec = map.Sectors[mo.Sector].Metrics;
            mo.FloorZ = sec.FloorHeight;
            mo.CeilingZ = sec.CeilingHeight;
        }

        if (mo.PlayerIndex < 0)
            return;

        var world = lookup.FindAncestorScope<WorldScope>(level);
        var session = world != null ? lookup.FindService<WorldSession>(world) : null;

        if (session != null && (uint)mo.PlayerIndex < WorldSession.MaxPlayers)
        {
            var player = session.Players[mo.PlayerIndex];
            player.Data.View.ViewZ = mo.Position.Z + player.Data.View.ViewHeight;
        }
    }

    private void SyncPlayerHealth(LevelScope level, EntMutIdx mo)
    {
        if (mo.PlayerIndex < 0)
            return;

        var world = lookup.FindAncestorScope<WorldScope>(level);
        var session = world != null ? lookup.FindService<WorldSession>(world) : null;

        if (session != null && (uint)mo.PlayerIndex < WorldSession.MaxPlayers)
            session.Players[mo.PlayerIndex].Data.Combat.Health = Math.Max(0, mo.Health);
    }

    private void SyncStateVisuals(EntMutIdx mo)
    {
        var def = DoomInfoCatalog.GetState(mo.State);
        mo.Tics = def.Tics;
        mo.Sprite = def.Sprite;
        mo.Frame = def.Frame;
    }

    private bool EndsWithToken(string name, string token) =>
        name.Equals(token, StringComparison.OrdinalIgnoreCase)
        || (name.Length > token.Length && name[^(token.Length + 1)] == '.'
            && name.AsSpan(name.Length - token.Length).Equals(token, StringComparison.OrdinalIgnoreCase));
}

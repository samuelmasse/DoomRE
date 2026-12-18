namespace DoomRE;

/// <summary>Advances map object finite-state transitions (<c>P_SetMobjState</c>) and dispatches <c>A_*</c> actions.</summary>
[Level]
public class LevelStateRunner(LevelMobjSpawner spawner)
{
    private Action<EntMutIdx, DoomActionId>? actionHandler;

    /// <summary>Binds the level's action dispatcher during <see cref="LevelSimulation"/> initialization.</summary>
    public void BindActionHandler(Action<EntMutIdx, DoomActionId> handler) => actionHandler = handler;

    /// <summary>Transitions <paramref name="ent"/> to <paramref name="stateId"/>, looping through 0-tic states.</summary>
    public bool SetMobjState(EntMutIdx ent, DoomStateId stateId)
    {
        var current = stateId;

        do
        {
            if (current == DoomStateId.S_NULL)
            {
                ent.State = DoomStateId.S_NULL;
                spawner.RemoveMobj(ent);
                return false;
            }

            var st = DoomInfoCatalog.GetState(current);
            ent.State = current;
            ent.Tics = st.Tics;
            ent.Sprite = st.Sprite;
            ent.Frame = st.Frame;

            if (st.Action != DoomActionId.None)
                actionHandler?.Invoke(ent, st.Action);

            if (ent.IsRemoved)
                return false;

            current = st.NextState;
        } while (ent.Tics == 0);

        return true;
    }
}

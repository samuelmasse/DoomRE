namespace DoomRE;

/// <summary>Bootstraps <see cref="AppScope"/> and opens <see cref="TasWatchState"/> for interactive TAS watching.</summary>
[Root]
public class TasWatchLoadState(RootScope root, RootState rootState, InjectorScopeGraph scopes) : State
{
    /// <inheritdoc />
    public override void Load()
    {
        var app = scopes.Scope<AppScope>(root, "DoomRE TAS Watcher");

        if (!app.Get<AppStart>().Initialize())
        {
            rootState.Current = app.New<MissingWadState>();
            return;
        }

        rootState.Current = app.New<TasWatchState>();
    }
}

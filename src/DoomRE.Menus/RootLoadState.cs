namespace DoomRE;

/// <summary>Bootstraps the DoomRE application scope from the engine root scope.</summary>
[Root]
public class RootLoadState(RootScope root, InjectorScopeGraph scopes) : State
{
    /// <inheritdoc />
    public override void Load()
    {
        if (!root.TryGetExisting<GameUserPaths>(out _))
            root.Add(new GameUserPaths(DoomLaunchRegistration.GameName));

        if (!root.TryGetExisting<ConfigLoadResult>(out _))
        {
            var fallbackConfig = DoomLaunchRegistration.CreateBuilder().Build([]);

            if (fallbackConfig.ErrorMessage == null && !fallbackConfig.Handled)
            {
                root.Handler(new RootConfigHandler(fallbackConfig));
                root.Add(fallbackConfig);
            }
        }

        var app = scopes.Scope<AppScope>(root, "DoomRE app");
        app.Get<AppStart>().Run();
    }
}

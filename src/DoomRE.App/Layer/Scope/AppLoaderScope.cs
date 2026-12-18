namespace DoomRE;

/// <summary>Transient setup and teardown scope for <see cref="AppScope"/>.</summary>
[AppLoader]
public class AppLoaderScope : InjectorScope<AppLoaderAttribute>;

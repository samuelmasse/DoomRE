namespace DoomRE;

/// <summary>Transient setup and teardown scope for <see cref="WorldScope"/>.</summary>
[WorldLoader]
public class WorldLoaderScope : InjectorScope<WorldLoaderAttribute>;

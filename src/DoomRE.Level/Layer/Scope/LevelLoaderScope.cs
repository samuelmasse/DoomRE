namespace DoomRE;

/// <summary>Transient setup and teardown scope for <see cref="LevelScope"/>.</summary>
[LevelLoader]
public class LevelLoaderScope : InjectorScope<LevelLoaderAttribute>;

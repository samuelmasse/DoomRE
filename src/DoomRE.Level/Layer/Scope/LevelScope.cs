namespace DoomRE;

/// <summary>Active loaded-map DI scope owning ECS Ents, geometry, collision, and simulation.</summary>
[Level]
public class LevelScope : InjectorScope<LevelAttribute>;

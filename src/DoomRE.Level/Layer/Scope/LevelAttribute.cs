namespace DoomRE;

/// <summary>Marks services owned by <see cref="LevelScope"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public class LevelAttribute : InjectorAttribute;

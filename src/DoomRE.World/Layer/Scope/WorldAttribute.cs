namespace DoomRE;

/// <summary>Marks services owned by <see cref="WorldScope"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public class WorldAttribute : InjectorAttribute;

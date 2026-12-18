namespace DoomRE;

/// <summary>Marks services owned by <see cref="AppScope"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public class AppAttribute : InjectorAttribute;

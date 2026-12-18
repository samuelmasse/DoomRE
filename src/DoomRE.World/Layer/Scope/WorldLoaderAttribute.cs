namespace DoomRE;

/// <summary>Marks loader and unloader services owned by <see cref="WorldLoaderScope"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public class WorldLoaderAttribute : InjectorAttribute;

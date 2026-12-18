namespace DoomRE;

/// <summary>Marks loader and unloader services owned by <see cref="LevelLoaderScope"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public class LevelLoaderAttribute : InjectorAttribute;

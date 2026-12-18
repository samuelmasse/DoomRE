namespace DoomRE;

/// <summary>Marks loader and unloader services owned by <see cref="AppLoaderScope"/>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public class AppLoaderAttribute : InjectorAttribute;

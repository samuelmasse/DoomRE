namespace DoomRE;

/// <summary>Headless networked peer app scope bundle used by <c>DoomRE.NetVerify</c>.</summary>
public readonly record struct NetNode(InjectorScopeGraph Scopes, AppScope App, AppWadContent Wad, NetLockstepSession Net);

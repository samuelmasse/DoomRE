namespace DoomRE;

/// <summary>Single discovered IWAD or PWAD file on disk.</summary>
public readonly record struct AppDiscoveredWad(string FileName, string FullPath, string SourceGroup);

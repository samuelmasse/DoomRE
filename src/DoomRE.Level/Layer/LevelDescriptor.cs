namespace DoomRE;

/// <summary>Seed descriptor identifying the map to load inside a <see cref="LevelScope"/>.</summary>
public readonly record struct LevelDescriptor(int Episode, int Map, string MapLumpName);

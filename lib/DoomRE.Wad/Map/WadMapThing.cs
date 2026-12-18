namespace DoomRE;

/// <summary>Raw THINGS lump entry describing an initial map spawn point or object.</summary>
public readonly record struct WadMapThing(Vec2i Position, short AngleDegrees, short Type, ushort Options);

namespace DoomRE;

/// <summary>Flags controlling blockmap ray traversal in <see cref="LevelGeomQueries.PathTraverse"/>.</summary>
[Flags]
public enum LevelTraceFlags
{
    None = 0,
    AddLines = 1,
    AddThings = 2,
    EarlyOut = 4,
}

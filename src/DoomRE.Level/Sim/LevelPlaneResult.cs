namespace DoomRE;

/// <summary>Result of a sector plane movement attempt (<c>result_e</c> in <c>p_spec.h</c>).</summary>
public enum LevelPlaneResult
{
    Ok = 0,
    Crushed = 1,
    PastDest = 2,
}

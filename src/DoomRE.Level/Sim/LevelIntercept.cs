namespace DoomRE;

/// <summary>Single raycast hit against either a map linedef or a map object (<c>intercept_t</c>).</summary>
public readonly record struct LevelIntercept(int Frac, bool IsLine, int Index);

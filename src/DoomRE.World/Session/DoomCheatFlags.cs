namespace DoomRE;

/// <summary>Player cheat and debug flags matching <c>cheat_t</c>.</summary>
[Flags]
public enum DoomCheatFlags
{
    None = 0,
    NoClip = 1,
    GodMode = 2,
    NoMomentum = 4,
}

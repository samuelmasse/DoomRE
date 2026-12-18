namespace DoomRE;

/// <summary>First-person weapon or muzzle-flash overlay sprite state (<c>pspdef_t</c>).</summary>
public struct DoomPspriteState
{
    /// <summary>Current finite state (<see cref="DoomStateId.S_NULL"/> when inactive).</summary>
    public DoomStateId State;
    /// <summary>Remaining tics in <see cref="State"/>.</summary>
    public int Tics;
    /// <summary>16.16 fixed-point screen offset relative to weapon baseline.</summary>
    public Vec2i Offset;
}

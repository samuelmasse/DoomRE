namespace DoomRE;

/// <summary>Aux parameters for reversible sector thinkers (crushing, texture change, light min/max).</summary>
public struct LevelSectorThinkerAux
{
    public int WaitTics;
    public int MinValue;
    public int MaxValue;
    public int NewFlat;
    public short NewSpecial;
    public short Tag;
    public bool Crush;
    public int OldDirection;
}

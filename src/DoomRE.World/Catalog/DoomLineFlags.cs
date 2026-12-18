namespace DoomRE;

/// <summary>Linedef attribute flags matching <c>ML_*</c> in <c>doomdata.h</c>.</summary>
[Flags]
public enum DoomLineFlags : ushort
{
    None = 0,
    Blocking = 1 << 0,
    BlockMonsters = 1 << 1,
    TwoSided = 1 << 2,
    DontPegTop = 1 << 3,
    DontPegBottom = 1 << 4,
    Secret = 1 << 5,
    SoundBlock = 1 << 6,
    DontDraw = 1 << 7,
    Mapped = 1 << 8,
}

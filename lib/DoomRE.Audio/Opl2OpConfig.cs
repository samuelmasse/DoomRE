namespace DoomRE;

/// <summary>Hardware-accurate YM3812 OPL2 operator parameters.</summary>
internal struct Opl2OpConfig
{
    internal byte Mult;
    internal byte TotalLevel;
    internal byte KslShift;
    internal byte AttackRate;
    internal byte DecayRate;
    internal byte SustainLevel;
    internal byte ReleaseRate;
    internal byte FlagsWave;
}

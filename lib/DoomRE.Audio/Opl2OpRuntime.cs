namespace DoomRE;

/// <summary>Live YM3812 OPL2 operator phase, 9-bit attenuation envelope, and feedback history.</summary>
internal struct Opl2OpRuntime
{
    internal uint PhaseAcc;
    internal int EnvLevel;
    internal byte EnvStage;
    internal short Out0;
    internal short Out1;
    internal int KslAtten;
    internal int KsrRate;
}

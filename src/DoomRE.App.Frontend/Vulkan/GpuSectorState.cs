namespace DoomRE;

/// <summary>Per-sector dynamic GPU state uploaded every frame for zero-rebuild doors, lifts, lights, and animated flats.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct GpuSectorState
{
    public const uint FlagFloorSky = 1u;
    public const uint FlagCeilSky = 2u;

    public float FloorZ;
    public float CeilZ;
    public uint FloorFlatId;
    public uint CeilFlatId;
    public float LightLevel;
    public uint Flags;
    public uint Pad0;
    public uint Pad1;
}

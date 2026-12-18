namespace DoomRE;

/// <summary>Per-sidedef dynamic GPU state uploaded every frame for animated walls, switches, and scrolling textures.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct GpuSidedefState
{
    public uint TopTex;
    public uint MidTex;
    public uint BotTex;
    public float ScrollX;
}

namespace DoomRE;

/// <summary>16-byte push constants for <c>DoomModern2D.slang</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Doom2DPushConstants
{
    public Vec2 ScreenSize;
    public uint PaletteRow;
    public uint Pad;
}

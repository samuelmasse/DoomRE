namespace DoomRE;

/// <summary>16-byte push constants for <c>DoomWipe.slang</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DoomWipePushConstants
{
    public Vec2 ScreenSize;
    public uint ColumnCount;
    public uint Pad;
}

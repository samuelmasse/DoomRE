namespace DoomRE;

/// <summary>80-byte push constants for <c>DoomFuzz.slang</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DoomFuzzPushConstants
{
    public Mat4 ViewProj;
    public Vec4 ScreenAndFuzz;
}

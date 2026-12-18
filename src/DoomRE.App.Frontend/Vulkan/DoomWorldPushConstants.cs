namespace DoomRE;

/// <summary>128-byte push constants for <c>DoomWorld.slang</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DoomWorldPushConstants
{
    public Mat4 ViewProj;
    public Vec4 CamPosAndAngle;
    public Vec4 ProjParams;
    public Vec4u RenderParams;
    public Vec4u ExtraParams;
}

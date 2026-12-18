namespace DoomRE;

/// <summary>80-byte push constants for <c>DoomSprite.slang</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DoomSpritePushConstants
{
    public Mat4 ViewProj;
    public Vec4u RenderParams;
}

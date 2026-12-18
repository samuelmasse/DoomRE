namespace DoomRE;

/// <summary>Per-frame camera transform, lighting modifiers, and viewport size for BSP rendering.</summary>
public struct BspCameraState
{
    public Vec3i Position;
    public uint Angle;
    public int ViewSin;
    public int ViewCos;
    public int ExtraLight;
    public int FixedColormap;
    public Vec2i ViewSize;
    public Vec2i ViewOrigin;
}

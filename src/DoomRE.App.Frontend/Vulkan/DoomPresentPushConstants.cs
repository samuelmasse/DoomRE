namespace DoomRE;

/// <summary>Push constants driving <c>DoomPresent.slang</c> aspect framing and palette lookup.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DoomPresentPushConstants
{
    /// <summary>Normalized destination rectangle (minX, minY, maxX, maxY) inside the swapchain image.</summary>
    public Vec4 DestRect;
    /// <summary>Indexed framebuffer dimensions in pixels.</summary>
    public Vec2u FramebufferSize;
    /// <summary>Palette table row selecting <c>palette + gamma * 14</c>.</summary>
    public uint PaletteRow;
    /// <summary>Reserved alignment padding.</summary>
    public uint Pad;
}

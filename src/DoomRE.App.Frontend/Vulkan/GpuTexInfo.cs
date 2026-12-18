namespace DoomRE;

/// <summary>GPU descriptor record locating one packed indexed texture, flat, sprite, or patch inside <see cref="AppVulkanAssets"/>.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct GpuTexInfo(uint offset, uint width, uint height, uint flags)
{
    public const uint FlagColumnMajor = 1u;

    public readonly uint Offset = offset;
    public readonly uint Width = width;
    public readonly uint Height = height;
    public readonly uint Flags = flags;
}

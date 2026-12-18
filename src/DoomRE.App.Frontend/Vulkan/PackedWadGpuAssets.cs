namespace DoomRE;

/// <summary>Packed CPU staging bundle produced by <see cref="AppVulkanAssetPacker"/> prior to GPU upload.</summary>
public readonly record struct PackedWadGpuAssets(
    uint[] TexelWords,
    GpuTexInfo[] TexInfos,
    uint[] ColormapWords,
    uint[] PaletteWords,
    uint FlatBaseId,
    uint SpriteBaseId,
    Dictionary<string, uint> PatchIds);

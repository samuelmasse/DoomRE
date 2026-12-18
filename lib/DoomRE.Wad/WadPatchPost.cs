namespace DoomRE;

/// <summary>Single opaque vertical run of pixels inside a DOOM column-post patch.</summary>
public readonly record struct WadPatchPost(int TopDelta, byte[] Pixels);

namespace DoomRE;

/// <summary>Single animation frame of a DOOM sprite with up to eight viewing-angle rotations.</summary>
public class WadSpriteFrame
{
    public const int RotationCount = 8;

    private readonly int[] patches = new int[RotationCount];
    private readonly bool[] flips = new bool[RotationCount];
    private bool rotate;

    /// <summary>Gets whether this frame uses distinct directional rotations.</summary>
    public bool HasRotations => rotate;

    /// <summary>Initializes all rotation slots as unassigned.</summary>
    public WadSpriteFrame()
    {
        patches.AsSpan().Fill(-1);
    }

    /// <summary>Assigns <paramref name="patchIndex"/> to rotation 0 (all angles) or 1..8.</summary>
    public void Install(int rotation, int patchIndex, bool flip)
    {
        if (rotation == 0)
        {
            rotate = false;

            for (var r = 0; r < RotationCount; r++)
            {
                patches[r] = patchIndex;
                flips[r] = flip;
            }

            return;
        }

        rotate = true;
        var slot = rotation - 1;
        patches[slot] = patchIndex;
        flips[slot] = flip;
    }

    /// <summary>Gets the sprite patch index for viewing rotation 0..7.</summary>
    public int GetPatch(int rotation) => patches[rotation & 7];

    /// <summary>Gets whether viewing rotation 0..7 is mirrored horizontally.</summary>
    public bool IsFlipped(int rotation) => flips[rotation & 7];
}

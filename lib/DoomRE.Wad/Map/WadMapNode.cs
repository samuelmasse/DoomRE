namespace DoomRE;

/// <summary>Raw NODES lump entry defining a 2D BSP partition line, child bounding boxes, and child indices.</summary>
public readonly record struct WadMapNode(
    Vec2i Origin,
    Vec2i Delta,
    Box2i RightBox,
    Box2i LeftBox,
    ushort RightChild,
    ushort LeftChild)
{
    public const ushort SubsectorFlag = 0x8000;
}

namespace DoomRE;

/// <summary>Runtime BSP node (<c>node_t</c>) in 16.16 fixed-point coordinates.</summary>
public readonly record struct LevelNode(
    Vec2i Origin,
    Vec2i Delta,
    Box2i RightBox,
    Box2i LeftBox,
    ushort RightChild,
    ushort LeftChild);

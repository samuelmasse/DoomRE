namespace DoomRE;

/// <summary>Projected scale, distance, and texture-offset geometry for a clipped wall span.</summary>
public readonly record struct BspWallGeometry(
    int Scale1,
    int Scale2,
    int ScaleStep,
    int Distance,
    int Offset,
    uint CenterAngle);

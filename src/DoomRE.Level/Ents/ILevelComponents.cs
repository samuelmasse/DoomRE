namespace DoomRE;

/// <summary>AlvorKit ECS component contract for DOOM map objects (<c>mobj_t</c>) and dynamic sector thinkers.</summary>
[Components]
public interface ILevelComponents
{
    [ComponentToString] int Slot { get; set; }
    [ComponentToString] DoomMobjType MobjType { get; set; }
    Vec3i Position { get; set; }
    Vec3i Momentum { get; set; }
    uint Angle { get; set; }
    DoomSpriteId Sprite { get; set; }
    int Frame { get; set; }
    int Subsector { get; set; }
    int Sector { get; set; }
    int FloorZ { get; set; }
    int CeilingZ { get; set; }
    int Radius { get; set; }
    int Height { get; set; }
    DoomStateId State { get; set; }
    int Tics { get; set; }
    DoomMobjFlags Flags { get; set; }
    int Health { get; set; }
    int MoveDir { get; set; }
    int MoveCount { get; set; }
    int ReactionTime { get; set; }
    int Threshold { get; set; }
    int TargetSlot { get; set; }
    int TracerSlot { get; set; }
    int PlayerIndex { get; set; }
    int LastLook { get; set; }
    int ValidCount { get; set; }
    int BlockCell { get; set; }
    WadMapThing SpawnPoint { get; set; }
    LevelSectorThinkerData SectorThinker { get; set; }
    LevelSectorThinkerAux SectorAux { get; set; }
    bool IsMobj { get; set; }
    bool IsSectorThinker { get; set; }
    bool IsRemoved { get; set; }
}

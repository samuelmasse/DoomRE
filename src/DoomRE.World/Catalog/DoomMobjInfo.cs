namespace DoomRE;

/// <summary>Static archetype metadata for one DOOM map object type (<c>mobjinfo_t</c>).</summary>
public readonly record struct DoomMobjInfo(
    int DoomEdNum,
    DoomStateId SpawnState,
    int SpawnHealth,
    DoomStateId SeeState,
    DoomSfxId SeeSound,
    int ReactionTime,
    DoomSfxId AttackSound,
    DoomStateId PainState,
    int PainChance,
    DoomSfxId PainSound,
    DoomStateId MeleeState,
    DoomStateId MissileState,
    DoomStateId DeathState,
    DoomStateId XDeathState,
    DoomSfxId DeathSound,
    int Speed,
    int Radius,
    int Height,
    int Mass,
    int Damage,
    DoomSfxId ActiveSound,
    DoomMobjFlags Flags,
    DoomStateId RaiseState);

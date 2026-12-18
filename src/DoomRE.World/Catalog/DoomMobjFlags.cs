namespace DoomRE;

/// <summary>Bit flags governing map object behavior matching <c>mobjflag_t</c>.</summary>
[Flags]
public enum DoomMobjFlags : uint
{
    None = 0u,
    Special = 1u << 0,
    Solid = 1u << 1,
    Shootable = 1u << 2,
    NoSector = 1u << 3,
    NoBlockmap = 1u << 4,
    Ambush = 1u << 5,
    JustHit = 1u << 6,
    JustAttacked = 1u << 7,
    SpawnCeiling = 1u << 8,
    NoGravity = 1u << 9,
    Dropoff = 1u << 10,
    Pickup = 1u << 11,
    NoClip = 1u << 12,
    Slide = 1u << 13,
    Float = 1u << 14,
    Teleport = 1u << 15,
    Missile = 1u << 16,
    Dropped = 1u << 17,
    Shadow = 1u << 18,
    NoBlood = 1u << 19,
    Corpse = 1u << 20,
    InFloat = 1u << 21,
    CountKill = 1u << 22,
    CountItem = 1u << 23,
    SkullFly = 1u << 24,
    NotDeathmatch = 1u << 25,
    TranslationMask = 0b11u << 26,
}

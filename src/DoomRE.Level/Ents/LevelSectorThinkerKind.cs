namespace DoomRE;

/// <summary>Kind of active dynamic sector thinker stored on a sector-thinker Ent.</summary>
public enum LevelSectorThinkerKind
{
    None = 0,
    Door = 1,
    Floor = 2,
    Ceiling = 3,
    Plat = 4,
    LightFlash = 5,
    Strobe = 6,
    Glow = 7,
    FireFlicker = 8,
}

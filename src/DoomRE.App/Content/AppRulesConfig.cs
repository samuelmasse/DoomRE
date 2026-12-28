namespace DoomRE;

/// <summary>Application-scope DOOM gameplay rule modifiers and exit banner overrides.</summary>
[App]
public record AppRulesConfig
{
    /// <summary>Gets whether monsters are suppressed on map load.</summary>
    [ConfigOption("Disable monsters on map load.")]
    public bool NoMonsters { get; init; }

    /// <summary>Gets whether monsters move and attack at Nightmare speed.</summary>
    [ConfigOption("Enable fast monsters.")]
    public bool Fast { get; init; }

    /// <summary>Gets whether killed monsters respawn periodically.</summary>
    [ConfigOption("Enable monster respawning.")]
    public bool Respawn { get; init; }

    /// <summary>Gets whether Deathmatch 1.0 rules are active.</summary>
    [ConfigOption("Enable Deathmatch 1.0 rules.")]
    public bool Deathmatch { get; init; }

    /// <summary>Gets whether Deathmatch 2.0 (item respawn) rules are active.</summary>
    [ConfigOption("Enable Deathmatch 2.0 rules (item respawns).")]
    public bool AltDeath { get; init; }

    /// <summary>Gets whether to print the ANSI ENDOOM exit screen even when stdout is redirected.</summary>
    [ConfigOption("Print the 80x25 ANSI ENDOOM banner on exit even when output is redirected.")]
    public bool Endoom { get; init; }
}

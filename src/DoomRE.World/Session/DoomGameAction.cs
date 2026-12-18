namespace DoomRE;

/// <summary>Deferred world state transition matching <c>gameaction_t</c>.</summary>
public enum DoomGameAction
{
    None = 0,
    LoadLevel = 1,
    NewGame = 2,
    LoadGame = 3,
    SaveGame = 4,
    PlayDemo = 5,
    Completed = 6,
    Victory = 7,
    WorldDone = 8,
}

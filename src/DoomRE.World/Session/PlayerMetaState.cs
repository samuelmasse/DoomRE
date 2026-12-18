namespace DoomRE;

/// <summary>Player counters, flags, and Ent slot links.</summary>
public struct PlayerMetaState
{
    public DoomCheatFlags Cheats;
    public int Refire;
    public int KillCount;
    public int ItemCount;
    public int SecretCount;
    public bool Backpack;
    public bool DidSecret;
    public int ColormapSlot;
}

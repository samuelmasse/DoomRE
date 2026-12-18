namespace DoomRE;

/// <summary>Per-player <c>BACKUPTICS</c> circular ring buffer for synchronized lockstep commands.</summary>
public class NetTicRing
{
    private readonly DoomTicCmd[,] cmds = new DoomTicCmd[NetConfig.MaxPlayers, NetConfig.BackupTics];
    private readonly int[,] stamps = new int[NetConfig.MaxPlayers, NetConfig.BackupTics];

    /// <summary>Clears all player command timestamps so the ring starts empty.</summary>
    public void Reset()
    {
        for (var p = 0; p < NetConfig.MaxPlayers; p++)
        {
            for (var t = 0; t < NetConfig.BackupTics; t++)
                stamps[p, t] = -1;
        }
    }

    /// <summary>Stores <paramref name="cmd"/> for <paramref name="playerSlot"/> at <paramref name="tic"/>.</summary>
    public void Store(int playerSlot, int tic, DoomTicCmd cmd)
    {
        var idx = tic % NetConfig.BackupTics;
        cmds[playerSlot, idx] = cmd;
        stamps[playerSlot, idx] = tic;
    }

    /// <summary>Finds the first player missing <paramref name="tic"/>, or returns -1 if all players are present.</summary>
    public int FindMissingPlayer(int tic, int playerCount)
    {
        var ringIdx = tic % NetConfig.BackupTics;

        for (var p = 0; p < playerCount; p++)
        {
            if (stamps[p, ringIdx] != tic)
                return p;
        }

        return -1;
    }

    /// <summary>Copies all <paramref name="playerCount"/> commands for <paramref name="tic"/> into <paramref name="dest"/>.</summary>
    public void CopyTic(int tic, int playerCount, Span<DoomTicCmd> dest)
    {
        var ringIdx = tic % NetConfig.BackupTics;
        dest.Clear();

        for (var p = 0; p < playerCount; p++)
            dest[p] = cmds[p, ringIdx];
    }

    /// <summary>Collects up to <paramref name="count"/> contiguous tics starting at <paramref name="firstTic"/>.</summary>
    public int CollectSlice(int sourceSlot, int firstTic, int count, Span<DoomTicCmd> dest)
    {
        var actual = 0;

        for (var i = 0; i < count && i < NetConfig.BackupTics && i < dest.Length; i++)
        {
            var t = firstTic + i;
            var idx = t % NetConfig.BackupTics;

            if (stamps[sourceSlot, idx] != t)
                break;

            dest[actual++] = cmds[sourceSlot, idx];
        }

        return actual;
    }
}

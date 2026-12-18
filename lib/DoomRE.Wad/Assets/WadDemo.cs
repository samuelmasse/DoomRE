namespace DoomRE;

/// <summary>Decoded DOOM v1.9 or v1.10 <c>.lmp</c> demo header and per-tic command sequence.</summary>
public class WadDemo(
    byte version,
    byte skill,
    byte episode,
    byte map,
    byte deathmatch,
    bool respawn,
    bool fast,
    bool noMonsters,
    byte consolePlayer,
    bool[] playersInGame,
    WadDemoTic[] tics)
{
    public const int HeaderLength = 13;
    public const byte DemoEndMarker = 0x80;
    public const byte Version19 = 109;
    public const byte Version110 = 110;

    /// <summary>Gets the demo format version byte (109 = DOS v1.9, 110 = Linux v1.10).</summary>
    public byte Version => version;
    /// <summary>Gets the difficulty skill (0..4).</summary>
    public byte Skill => skill;
    /// <summary>Gets the starting episode (1..4).</summary>
    public byte Episode => episode;
    /// <summary>Gets the starting map (1..32).</summary>
    public byte Map => map;
    /// <summary>Gets the deathmatch mode (0 = coop/SP, 1 = DM1, 2 = DM2).</summary>
    public byte Deathmatch => deathmatch;
    /// <summary>Gets whether monster respawn is active.</summary>
    public bool Respawn => respawn;
    /// <summary>Gets whether fast monsters are active.</summary>
    public bool Fast => fast;
    /// <summary>Gets whether monsters are suppressed.</summary>
    public bool NoMonsters => noMonsters;
    /// <summary>Gets the recording console player slot (0..3).</summary>
    public byte ConsolePlayer => consolePlayer;
    /// <summary>Gets the 4-element active player mask.</summary>
    public ReadOnlySpan<bool> PlayersInGame => playersInGame;
    /// <summary>Gets the flat sequence of active-player tic commands.</summary>
    public ReadOnlySpan<WadDemoTic> Tics => tics;

    /// <summary>Gets the number of active players recorded per tic.</summary>
    public int ActivePlayerCount
    {
        get
        {
            var count = 0;

            for (var i = 0; i < playersInGame.Length; i++)
            {
                if (playersInGame[i])
                    count++;
            }

            return count;
        }
    }

    /// <summary>Parses a DOOM v1.9/v1.10 demo lump.</summary>
    public static WadDemo Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderLength)
            throw new InvalidDataException($"Demo lump too short ({data.Length} bytes).");

        var players = new[] { data[9] != 0, data[10] != 0, data[11] != 0, data[12] != 0 };
        var cmdList = new List<WadDemoTic>((data.Length - HeaderLength) / 4);
        var pos = HeaderLength;

        while (pos < data.Length && data[pos] != DemoEndMarker && pos + 4 <= data.Length)
        {
            cmdList.Add(new((sbyte)data[pos], (sbyte)data[pos + 1], (sbyte)data[pos + 2], data[pos + 3]));
            pos += 4;
        }

        return new(
            data[0],
            data[1],
            data[2],
            data[3],
            data[4],
            data[5] != 0,
            data[6] != 0,
            data[7] != 0,
            data[8],
            players,
            [.. cmdList]);
    }

    /// <summary>Serializes this demo back to standard <c>.lmp</c> binary format.</summary>
    public byte[] ToBytes()
    {
        var output = new byte[HeaderLength + tics.Length * 4 + 1];
        output[0] = version;
        output[1] = skill;
        output[2] = episode;
        output[3] = map;
        output[4] = deathmatch;
        output[5] = respawn ? (byte)1 : (byte)0;
        output[6] = fast ? (byte)1 : (byte)0;
        output[7] = noMonsters ? (byte)1 : (byte)0;
        output[8] = consolePlayer;

        for (var i = 0; i < 4; i++)
            output[9 + i] = playersInGame[i] ? (byte)1 : (byte)0;

        var pos = HeaderLength;

        for (var i = 0; i < tics.Length; i++)
        {
            var t = tics[i];
            output[pos] = (byte)t.ForwardMove;
            output[pos + 1] = (byte)t.SideMove;
            output[pos + 2] = (byte)t.AngleTurnHigh;
            output[pos + 3] = t.Buttons;
            pos += 4;
        }

        output[pos] = DemoEndMarker;
        return output;
    }
}

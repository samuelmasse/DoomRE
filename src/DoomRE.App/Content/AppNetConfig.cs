namespace DoomRE;

/// <summary>Application-scope UDP lockstep multiplayer overrides.</summary>
[App]
public record AppNetConfig
{
    /// <summary>Gets the requested multiplayer host player count (2..4), or 0 for offline play.</summary>
    [ConfigOption("Host a 2 to 4 player UDP lockstep game as Player 1.", ValidValuesHint = "0 or 2..4")]
    public int Host { get; init; }

    /// <summary>Gets an optional remote host address (ip or ip:port) to join as a multiplayer client.</summary>
    [ConfigOption("Join a hosted UDP lockstep game at ip or ip:port.")]
    public string? Join { get; init; }

    /// <summary>Gets the UDP port used for hosting or joining multiplayer games.</summary>
    [ConfigOption("UDP port for multiplayer hosting or joining (1024..65535).", ValidValuesHint = "1024..65535")]
    public int Port { get; init; } = 5029;

    /// <summary>Gets whether redundant tic packets are included for packet-loss tolerance.</summary>
    [ConfigOption("Send redundant tic packets for packet-loss tolerance.")]
    public bool ExtraTic { get; init; }
}

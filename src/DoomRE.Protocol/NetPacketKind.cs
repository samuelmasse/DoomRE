namespace DoomRE;

/// <summary>Wire packet types exchanged over UDP for 4-player DOOM lockstep multiplayer.</summary>
public enum NetPacketKind : byte
{
    JoinRequest = 1,
    JoinAccept = 2,
    StartGame = 3,
    TicBundle = 4,
    RetransmitRequest = 5,
    Disconnect = 6,
    Chat = 7,
}

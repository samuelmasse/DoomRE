namespace DoomRE;

/// <summary>Protocol constants matching classic DOOM <c>BACKUPTICS</c> lockstep networking.</summary>
public static class NetConfig
{
    public const uint ProtocolMagic = 0x4E524D44u;
    public const byte ProtocolVersion = 1;
    public const int DefaultPort = 5029;
    public const int BackupTics = 12;
    public const int MaxPlayers = WorldSession.MaxPlayers;
    public const int HeaderBytes = 14;
    public const int TicCmdWireBytes = 8;
}

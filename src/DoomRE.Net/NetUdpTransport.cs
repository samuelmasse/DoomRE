namespace DoomRE;

/// <summary>Non-blocking UDP datagram socket and peer endpoint table backing <see cref="NetLockstepSession"/>.</summary>
public class NetUdpTransport
{
    private readonly IPEndPoint?[] peerEndpoints = new IPEndPoint?[NetConfig.MaxPlayers];
    private readonly byte[] sendBuf = new byte[256];
    private readonly byte[] recvBuf = new byte[512];
    private Socket? socket;

    /// <summary>Gets whether a UDP socket is currently open.</summary>
    public bool IsOpen => socket != null;
    /// <summary>Gets the scratch packet encoding buffer.</summary>
    public byte[] SendBuffer => sendBuf;
    /// <summary>Gets the peer endpoint slot table (index 0 = host, 1..3 = clients).</summary>
    public IPEndPoint?[] PeerEndpoints => peerEndpoints;

    /// <summary>Opens a non-blocking UDP socket bound to <paramref name="bindEndPoint"/>.</summary>
    public void Open(IPEndPoint bindEndPoint)
    {
        Close();
        peerEndpoints.AsSpan().Clear();
        var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)
        {
            Blocking = false,
        };
        sock.Bind(bindEndPoint);
        socket = sock;
    }

    /// <summary>Drains all queued UDP datagrams and invokes <paramref name="onPacket"/> for valid frames.</summary>
    public void ReceiveAll(Action<NetPacketKind, ReadOnlySpan<byte>, IPEndPoint> onPacket)
    {
        if (socket == null)
            return;

        EndPoint remote = new IPEndPoint(IPAddress.Any, 0);

        while (socket.Available > 0)
        {
            var received = socket.ReceiveFrom(recvBuf, SocketFlags.None, ref remote);

            if (received <= 0 || remote is not IPEndPoint sender)
                continue;

            if (NetPacketCodec.TryValidate(recvBuf.AsSpan(0, received), out var kind, out var payload))
                onPacket(kind, payload, sender);
        }
    }

    /// <summary>Sends <paramref name="length"/> bytes from <see cref="SendBuffer"/> directly to <paramref name="target"/>.</summary>
    public void SendTo(int length, IPEndPoint target) =>
        socket?.SendTo(sendBuf, 0, length, SocketFlags.None, target);

    /// <summary>Broadcasts <paramref name="length"/> bytes from <see cref="SendBuffer"/> to all active peers.</summary>
    public void Broadcast(int length, bool isHost, int playerCount, IPEndPoint? exclude)
    {
        if (socket == null)
            return;

        if (!isHost)
        {
            if (peerEndpoints[0] != null)
                socket.SendTo(sendBuf, 0, length, SocketFlags.None, peerEndpoints[0]!);

            return;
        }

        for (var i = 1; i < playerCount; i++)
        {
            var ep = peerEndpoints[i];

            if (ep != null && !Equals(ep, exclude))
                socket.SendTo(sendBuf, 0, length, SocketFlags.None, ep);
        }
    }

    /// <summary>Closes and releases the active UDP socket.</summary>
    public void Close()
    {
        socket?.Dispose();
        socket = null;
        peerEndpoints.AsSpan().Clear();
    }

    /// <summary>Parses a <c>host[:port]</c> string into an IPv4 <see cref="IPEndPoint"/>.</summary>
    public static IPEndPoint ParseEndPoint(string text, int defaultPort)
    {
        var colon = text.LastIndexOf(':');
        var host = colon > 0 ? text[..colon] : text;
        var port = colon > 0 && int.TryParse(text[(colon + 1)..], out var parsed) ? parsed : defaultPort;
        var ip = IPAddress.TryParse(host, out var direct)
            ? direct
            : Dns.GetHostAddresses(host, AddressFamily.InterNetwork)[0];
        return new(ip, port);
    }
}

namespace DoomRE;

/// <summary>4-player UDP lockstep transport, lobby handshake, BACKUPTICS ring, and consistency validator (<c>d_net.c</c>).</summary>
[App]
public class NetLockstepSession(Log log) : IDisposable
{
    private readonly NetUdpTransport transport = new();
    private readonly NetTicRing ring = new();
    private readonly uint[] clientNonces = new uint[NetConfig.MaxPlayers];
    private readonly Queue<NetChatMessage> incomingChat = [];
    private NetSessionMeta meta;
    private NetStartPacket startInfo;

    /// <summary>Gets whether multiplayer networking is active.</summary>
    public bool IsActive => transport.IsOpen;
    /// <summary>Gets whether the lobby handshake finished and synchronized gameplay has started.</summary>
    public bool IsStarted => meta.Started;
    /// <summary>Gets whether this node is the host (slot 0).</summary>
    public bool IsHost => meta.IsHost;
    /// <summary>Gets this node's assigned player index (0..3).</summary>
    public int LocalPlayerSlot => meta.LocalSlot;
    /// <summary>Gets the total synchronized player count (2..4).</summary>
    public int PlayerCount => meta.PlayerCount;
    /// <summary>Gets the synchronized start packet received/broadcast at game start.</summary>
    public NetStartPacket StartInfo => startInfo;
    /// <summary>Gets the number of consistency mismatches detected.</summary>
    public int ConsistencyFailures => meta.ConsistencyFailures;

    /// <summary>Opens a UDP host socket on <paramref name="port"/> waiting for <paramref name="playerCount"/> players.</summary>
    public void StartHost(int port, int playerCount, NetStartPacket startConfig, bool extraTic)
    {
        Close();
        ResetBuffers();
        transport.Open(new(IPAddress.Any, port));
        var count = Math.Clamp(playerCount, 2, NetConfig.MaxPlayers);
        startInfo = startConfig with { PlayerCount = (byte)count };
        meta = new() { IsHost = true, LocalSlot = 0, PlayerCount = count, JoinedMask = 1, ExtraTic = extraTic };
        log.Info($"NetLockstep host listening on UDP :{port} for {meta.PlayerCount} players.");
    }

    /// <summary>Opens a UDP client socket connecting to <paramref name="hostAddress"/>.</summary>
    public void StartClient(string hostAddress, int defaultPort, bool extraTic)
    {
        Close();
        ResetBuffers();
        var hostEp = NetUdpTransport.ParseEndPoint(hostAddress, defaultPort);
        transport.Open(new(IPAddress.Any, 0));
        transport.PeerEndpoints[0] = hostEp;
        startInfo = default;
        var nonce = (uint)(Environment.TickCount64 & 0xFFFFFFFF);
        meta = new() { IsHost = false, LocalSlot = -1, ClientNonce = nonce, ExtraTic = extraTic };
        SendJoinRequest();
        log.Info($"NetLockstep client connecting to {hostEp}.");
    }

    /// <summary>Drains all pending UDP datagrams, advances lobby handshake, and handles retransmits.</summary>
    public void Poll()
    {
        if (!transport.IsOpen)
            return;

        if (!meta.Started && !meta.IsHost)
            SendJoinRequest();

        transport.ReceiveAll(HandlePacket);
    }

    /// <summary>Queues and transmits the local player's <paramref name="cmd"/> for <paramref name="tic"/>.</summary>
    public void SubmitLocalTic(int tic, DoomTicCmd cmd)
    {
        if (!transport.IsOpen || !meta.Started || meta.LocalSlot < 0)
            return;

        ring.Store(meta.LocalSlot, tic, cmd);
        var bundleCount = meta.ExtraTic && tic > 0 ? 2 : 1;
        SendTicBundleFromSlot(meta.LocalSlot, tic - bundleCount + 1, bundleCount, null, null);
    }

    /// <summary>Copies all active players' commands for <paramref name="tic"/> into <paramref name="dest"/> if ready.</summary>
    public bool TryConsumeTic(int tic, Span<DoomTicCmd> dest)
    {
        if (!meta.Started)
            return false;

        var missing = ring.FindMissingPlayer(tic, meta.PlayerCount);

        if (missing >= 0)
        {
            RequestRetransmit(missing, tic);
            return false;
        }

        ring.CopyTic(tic, meta.PlayerCount, dest);
        return true;
    }

    /// <summary>Verifies each remote player's <see cref="DoomTicCmd.Consistancy"/> against local simulation state.</summary>
    public bool VerifyConsistency(int tic, ReadOnlySpan<DoomTicCmd> commands, Func<int, short> computeLocal)
    {
        var ok = true;

        for (var p = 0; p < meta.PlayerCount; p++)
        {
            if (p == meta.LocalSlot)
                continue;

            var expected = computeLocal(p);
            var actual = commands[p].Consistancy;

            if (tic > 0 && actual != 0 && expected != actual)
            {
                meta.ConsistencyFailures++;
                ok = false;
                log.Warn($"Consistency failure at tic {tic} for player {p}: local={expected}, remote={actual}.");
            }
        }

        return ok;
    }

    /// <summary>Broadcasts a multiplayer HUD chat message to all connected peers.</summary>
    public void SendChat(string text)
    {
        if (!transport.IsOpen || !meta.Started || meta.LocalSlot < 0 || string.IsNullOrWhiteSpace(text))
            return;

        var len = NetPacketCodec.EncodeChat(transport.SendBuffer, new((byte)meta.LocalSlot, text.Trim()));
        transport.Broadcast(len, meta.IsHost, meta.PlayerCount, null);
    }

    /// <summary>Dequeues the next incoming remote chat message, if any.</summary>
    public bool TryDequeueChat(out NetChatMessage message) => incomingChat.TryDequeue(out message);

    /// <summary>Sends a clean disconnect notice and closes the UDP socket.</summary>
    public void Close()
    {
        if (!transport.IsOpen)
            return;

        if (meta.LocalSlot >= 0)
        {
            var len = NetPacketCodec.EncodeDisconnect(transport.SendBuffer, (byte)meta.LocalSlot);
            transport.Broadcast(len, meta.IsHost, meta.PlayerCount, null);
        }

        transport.Close();
        meta = default;
        startInfo = default;
        incomingChat.Clear();
    }

    /// <inheritdoc />
    public void Dispose() => Close();

    private void HandlePacket(NetPacketKind kind, ReadOnlySpan<byte> payload, IPEndPoint sender)
    {
        switch (kind)
        {
            case NetPacketKind.JoinRequest when meta.IsHost:
                if (NetPacketCodec.TryDecodeJoinRequest(payload, out var req))
                    HandleJoinRequest(req, sender);
                break;
            case NetPacketKind.JoinAccept when !meta.IsHost:
                if (NetPacketCodec.TryDecodeJoinAccept(payload, out var acc))
                {
                    meta.LocalSlot = acc.AssignedSlot;
                    meta.PlayerCount = acc.PlayerCount;
                }
                break;
            case NetPacketKind.StartGame when !meta.IsHost:
                if (NetPacketCodec.TryDecodeStartGame(payload, out var start))
                {
                    startInfo = start;
                    meta.PlayerCount = start.PlayerCount;
                    meta.Started = true;
                }
                break;
            case NetPacketKind.TicBundle:
                if (NetPacketCodec.TryDecodeTicBundle(payload, out var bundle))
                    HandleTicBundle(bundle, sender);
                break;
            case NetPacketKind.RetransmitRequest:
                if (NetPacketCodec.TryDecodeRetransmit(payload, out var retx))
                    HandleRetransmitRequest(retx, sender);
                break;
            case NetPacketKind.Chat:
                HandleChatPacket(payload, sender);
                break;
        }
    }

    private void HandleChatPacket(ReadOnlySpan<byte> payload, IPEndPoint sender)
    {
        if (!NetPacketCodec.TryDecodeChat(payload, out var chat))
            return;

        incomingChat.Enqueue(chat);

        if (meta.IsHost)
        {
            var relayLen = NetPacketCodec.EncodeChat(transport.SendBuffer, chat);
            transport.Broadcast(relayLen, meta.IsHost, meta.PlayerCount, sender);
        }
    }

    private void HandleJoinRequest(NetJoinRequest req, IPEndPoint sender)
    {
        var slot = FindOrAssignClientSlot(req.ClientNonce, sender);

        if (slot < 0)
            return;

        var accLen = NetPacketCodec.EncodeJoinAccept(
            transport.SendBuffer,
            new((byte)slot, (byte)meta.PlayerCount, startInfo.Skill));
        transport.SendTo(accLen, sender);

        var expectedMask = (1 << meta.PlayerCount) - 1;

        if ((meta.JoinedMask & expectedMask) == expectedMask)
        {
            meta.Started = true;
            var startLen = NetPacketCodec.EncodeStartGame(transport.SendBuffer, startInfo);
            transport.Broadcast(startLen, meta.IsHost, meta.PlayerCount, null);
        }
    }

    private int FindOrAssignClientSlot(uint nonce, IPEndPoint sender)
    {
        var peers = transport.PeerEndpoints;

        for (var i = 1; i < meta.PlayerCount; i++)
        {
            if (clientNonces[i] == nonce && nonce != 0)
            {
                peers[i] = sender;
                return i;
            }
        }

        for (var i = 1; i < meta.PlayerCount; i++)
        {
            if (peers[i] == null)
            {
                peers[i] = sender;
                clientNonces[i] = nonce;
                meta.JoinedMask |= 1 << i;
                return i;
            }
        }

        return -1;
    }

    private void HandleTicBundle(NetTicBundle bundle, IPEndPoint sender)
    {
        if (bundle.PlayerSlot >= meta.PlayerCount)
            return;

        for (var i = 0; i < bundle.Commands.Length; i++)
            ring.Store(bundle.PlayerSlot, bundle.StartTic + i, bundle.Commands[i]);

        if (meta.IsHost && bundle.PlayerSlot != 0)
            SendTicBundleFromSlot(bundle.PlayerSlot, bundle.StartTic, bundle.Commands.Length, sender, null);
    }

    private void HandleRetransmitRequest(NetRetransmitRequest req, IPEndPoint sender)
    {
        if (meta.IsHost)
        {
            for (var p = 0; p < meta.PlayerCount; p++)
            {
                if (p != req.RequesterSlot)
                    SendTicBundleFromSlot(p, req.FromTic, 1, null, sender);
            }
        }
        else if (meta.LocalSlot >= 0)
            SendTicBundleFromSlot(meta.LocalSlot, req.FromTic, 1, null, sender);
    }

    private void SendJoinRequest()
    {
        if (!transport.IsOpen || transport.PeerEndpoints[0] == null)
            return;

        var len = NetPacketCodec.EncodeJoinRequest(transport.SendBuffer, new(meta.ClientNonce, 0));
        transport.SendTo(len, transport.PeerEndpoints[0]!);
    }

    private void RequestRetransmit(int missingPlayer, int tic)
    {
        if (!transport.IsOpen || meta.LocalSlot < 0)
            return;

        var target = meta.IsHost ? transport.PeerEndpoints[missingPlayer] : transport.PeerEndpoints[0];

        if (target == null)
            return;

        var len = NetPacketCodec.EncodeRetransmit(transport.SendBuffer, new((byte)meta.LocalSlot, tic));
        transport.SendTo(len, target);
    }

    private void SendTicBundleFromSlot(int sourceSlot, int firstTic, int count, IPEndPoint? exclude, IPEndPoint? directTarget)
    {
        if (!transport.IsOpen || firstTic < 0)
            return;

        Span<DoomTicCmd> slice = stackalloc DoomTicCmd[NetConfig.BackupTics];
        var actual = ring.CollectSlice(sourceSlot, firstTic, count, slice);

        if (actual == 0)
            return;

        var len = NetPacketCodec.EncodeTicBundle(
            transport.SendBuffer,
            (byte)sourceSlot,
            firstTic,
            firstTic + actual - 1,
            slice[..actual]);

        if (directTarget != null)
            transport.SendTo(len, directTarget);
        else transport.Broadcast(len, meta.IsHost, meta.PlayerCount, exclude);
    }

    private void ResetBuffers()
    {
        clientNonces.AsSpan().Clear();
        incomingChat.Clear();
        ring.Reset();
    }

    private struct NetSessionMeta
    {
        public bool IsHost;
        public bool Started;
        public bool ExtraTic;
        public int LocalSlot;
        public int PlayerCount;
        public int JoinedMask;
        public uint ClientNonce;
        public int ConsistencyFailures;
    }
}

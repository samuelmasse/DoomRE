namespace DoomRE;

/// <summary>Binary wire encoder and integrity-checked decoder for DOOM UDP lockstep packets.</summary>
public static class NetPacketCodec
{
    public const int MaxChatLength = 64;

    /// <summary>Encodes a <see cref="NetJoinRequest"/> packet.</summary>
    public static int EncodeJoinRequest(Span<byte> buffer, NetJoinRequest req)
    {
        WriteHeader(buffer, NetPacketKind.JoinRequest);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[6..10], req.ClientNonce);
        buffer[10] = req.RequestedMission;
        return FinalizePacket(buffer, 11);
    }

    /// <summary>Encodes a <see cref="NetJoinAccept"/> packet.</summary>
    public static int EncodeJoinAccept(Span<byte> buffer, NetJoinAccept acc)
    {
        WriteHeader(buffer, NetPacketKind.JoinAccept);
        buffer[6] = acc.AssignedSlot;
        buffer[7] = acc.PlayerCount;
        buffer[8] = acc.LocalSkill;
        return FinalizePacket(buffer, 9);
    }

    /// <summary>Encodes a <see cref="NetStartPacket"/> packet.</summary>
    public static int EncodeStartGame(Span<byte> buffer, NetStartPacket start)
    {
        WriteHeader(buffer, NetPacketKind.StartGame);
        buffer[6] = start.PlayerCount;
        buffer[7] = start.Skill;
        buffer[8] = start.Episode;
        buffer[9] = start.Map;
        buffer[10] = start.Deathmatch;
        buffer[11] = start.RuleFlags;
        return FinalizePacket(buffer, 12);
    }

    /// <summary>Encodes a <see cref="NetTicBundle"/> containing up to <see cref="NetConfig.BackupTics"/> commands.</summary>
    public static int EncodeTicBundle(Span<byte> buffer, byte playerSlot, int startTic, int ackTic, ReadOnlySpan<DoomTicCmd> cmds)
    {
        var count = Math.Min(cmds.Length, NetConfig.BackupTics);
        WriteHeader(buffer, NetPacketKind.TicBundle);
        buffer[6] = playerSlot;
        buffer[7] = (byte)count;
        BinaryPrimitives.WriteInt32LittleEndian(buffer[8..12], startTic);
        BinaryPrimitives.WriteInt32LittleEndian(buffer[12..16], ackTic);
        var pos = 16;

        for (var i = 0; i < count; i++)
        {
            var c = cmds[i];
            buffer[pos] = (byte)c.ForwardMove;
            buffer[pos + 1] = (byte)c.SideMove;
            BinaryPrimitives.WriteInt16LittleEndian(buffer.Slice(pos + 2, 2), c.AngleTurn);
            BinaryPrimitives.WriteInt16LittleEndian(buffer.Slice(pos + 4, 2), c.Consistancy);
            buffer[pos + 6] = c.ChatChar;
            buffer[pos + 7] = c.Buttons;
            pos += NetConfig.TicCmdWireBytes;
        }

        return FinalizePacket(buffer, pos);
    }

    /// <summary>Encodes a <see cref="NetRetransmitRequest"/> packet.</summary>
    public static int EncodeRetransmit(Span<byte> buffer, NetRetransmitRequest req)
    {
        WriteHeader(buffer, NetPacketKind.RetransmitRequest);
        buffer[6] = req.RequesterSlot;
        BinaryPrimitives.WriteInt32LittleEndian(buffer[7..11], req.FromTic);
        return FinalizePacket(buffer, 11);
    }

    /// <summary>Encodes a clean <see cref="NetPacketKind.Disconnect"/> notice for <paramref name="playerSlot"/>.</summary>
    public static int EncodeDisconnect(Span<byte> buffer, byte playerSlot)
    {
        WriteHeader(buffer, NetPacketKind.Disconnect);
        buffer[6] = playerSlot;
        return FinalizePacket(buffer, 7);
    }

    /// <summary>Encodes a <see cref="NetChatMessage"/> packet (up to 64 printable ASCII characters).</summary>
    public static int EncodeChat(Span<byte> buffer, NetChatMessage chat)
    {
        WriteHeader(buffer, NetPacketKind.Chat);
        buffer[6] = chat.SenderSlot;
        var text = chat.Text ?? "";
        var len = 0;

        for (var i = 0; i < text.Length && len < MaxChatLength; i++)
        {
            var ch = text[i];

            if (ch is >= ' ' and <= '~')
                buffer[8 + len++] = (byte)ch;
        }

        buffer[7] = (byte)len;
        return FinalizePacket(buffer, 8 + len);
    }

    /// <summary>Validates packet magic, version, and checksum, returning the packet kind and payload slice.</summary>
    public static bool TryValidate(ReadOnlySpan<byte> packet, out NetPacketKind kind, out ReadOnlySpan<byte> payload)
    {
        kind = default;
        payload = default;

        if (packet.Length < NetConfig.HeaderBytes)
            return false;

        if (BinaryPrimitives.ReadUInt32LittleEndian(packet[0..4]) != NetConfig.ProtocolMagic)
            return false;

        if (packet[4] != NetConfig.ProtocolVersion)
            return false;

        var payloadEnd = packet.Length - 8;
        var expected = BinaryPrimitives.ReadUInt64LittleEndian(packet[payloadEnd..]);

        if (ComputeChecksum(packet[..payloadEnd]) != expected)
            return false;

        kind = (NetPacketKind)packet[5];
        payload = packet[6..payloadEnd];
        return true;
    }

    /// <summary>Decodes a validated <see cref="NetJoinRequest"/> payload.</summary>
    public static bool TryDecodeJoinRequest(ReadOnlySpan<byte> payload, out NetJoinRequest req)
    {
        if (payload.Length < 5)
        {
            req = default;
            return false;
        }

        req = new(BinaryPrimitives.ReadUInt32LittleEndian(payload[0..4]), payload[4]);
        return true;
    }

    /// <summary>Decodes a validated <see cref="NetJoinAccept"/> payload.</summary>
    public static bool TryDecodeJoinAccept(ReadOnlySpan<byte> payload, out NetJoinAccept acc)
    {
        if (payload.Length < 3)
        {
            acc = default;
            return false;
        }

        acc = new(payload[0], payload[1], payload[2]);
        return true;
    }

    /// <summary>Decodes a validated <see cref="NetStartPacket"/> payload.</summary>
    public static bool TryDecodeStartGame(ReadOnlySpan<byte> payload, out NetStartPacket start)
    {
        if (payload.Length < 6)
        {
            start = default;
            return false;
        }

        start = new(payload[0], payload[1], payload[2], payload[3], payload[4], payload[5]);
        return true;
    }

    /// <summary>Decodes a validated <see cref="NetTicBundle"/> payload.</summary>
    public static bool TryDecodeTicBundle(ReadOnlySpan<byte> payload, out NetTicBundle bundle)
    {
        if (payload.Length < 10)
        {
            bundle = default;
            return false;
        }

        var slot = payload[0];
        var count = (int)payload[1];

        if (count > NetConfig.BackupTics || payload.Length < 10 + count * NetConfig.TicCmdWireBytes)
        {
            bundle = default;
            return false;
        }

        var startTic = BinaryPrimitives.ReadInt32LittleEndian(payload[2..6]);
        var ackTic = BinaryPrimitives.ReadInt32LittleEndian(payload[6..10]);
        var cmds = new DoomTicCmd[count];
        var pos = 10;

        for (var i = 0; i < count; i++)
        {
            cmds[i] = new()
            {
                ForwardMove = (sbyte)payload[pos],
                SideMove = (sbyte)payload[pos + 1],
                AngleTurn = BinaryPrimitives.ReadInt16LittleEndian(payload.Slice(pos + 2, 2)),
                Consistancy = BinaryPrimitives.ReadInt16LittleEndian(payload.Slice(pos + 4, 2)),
                ChatChar = payload[pos + 6],
                Buttons = payload[pos + 7],
            };
            pos += NetConfig.TicCmdWireBytes;
        }

        bundle = new(slot, startTic, ackTic, cmds);
        return true;
    }

    /// <summary>Decodes a validated <see cref="NetRetransmitRequest"/> payload.</summary>
    public static bool TryDecodeRetransmit(ReadOnlySpan<byte> payload, out NetRetransmitRequest req)
    {
        if (payload.Length < 5)
        {
            req = default;
            return false;
        }

        req = new(payload[0], BinaryPrimitives.ReadInt32LittleEndian(payload[1..5]));
        return true;
    }

    /// <summary>Decodes a validated <see cref="NetChatMessage"/> payload.</summary>
    public static bool TryDecodeChat(ReadOnlySpan<byte> payload, out NetChatMessage chat)
    {
        if (payload.Length < 2)
        {
            chat = default;
            return false;
        }

        var len = (int)payload[1];

        if (len > MaxChatLength || payload.Length < 2 + len)
        {
            chat = default;
            return false;
        }

        var chars = len > 0 ? stackalloc char[len] : [];

        for (var i = 0; i < len; i++)
            chars[i] = (char)payload[2 + i];

        chat = new(payload[0], new string(chars));
        return true;
    }

    private static void WriteHeader(Span<byte> buffer, NetPacketKind kind)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[0..4], NetConfig.ProtocolMagic);
        buffer[4] = NetConfig.ProtocolVersion;
        buffer[5] = (byte)kind;
    }

    private static int FinalizePacket(Span<byte> buffer, int payloadEnd)
    {
        var checksum = ComputeChecksum(buffer[..payloadEnd]);
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.Slice(payloadEnd, 8), checksum);
        return payloadEnd + 8;
    }

    private static ulong ComputeChecksum(ReadOnlySpan<byte> bytes)
    {
        var acc = new AdditiveChecksum64();

        for (var i = 0; i < bytes.Length; i++)
            acc.Add((uint)bytes[i] * (uint)(i + 1));

        return acc.Value;
    }
}

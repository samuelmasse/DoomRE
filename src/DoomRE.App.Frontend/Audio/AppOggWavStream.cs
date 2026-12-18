namespace DoomRE;

/// <summary>Streaming seekable RIFF/WAVE <see cref="IPcmStream"/> backed by miniaudio's native <c>libvorbis</c> decoder.</summary>
public unsafe class AppOggWavStream : IPcmStream
{
    private const int ChannelCount = 2;
    private const int BytesPerFrame = ChannelCount * 2;

    private readonly Ma ma;
    private readonly byte[] header;
    private readonly long totalLength;
    private readonly long totalFrames;
    private GCHandle pinnedOgg;
    private MaDecoder* decoder;
    private long position;
    private long currentFrame;

    private AppOggWavStream(Ma ma, GCHandle pinnedOgg, MaDecoder* decoder, int sampleRate, long totalFrames)
    {
        this.ma = ma;
        this.pinnedOgg = pinnedOgg;
        this.decoder = decoder;
        this.totalFrames = totalFrames;
        var dataBytes = totalFrames * BytesPerFrame;
        totalLength = WavCodec.HeaderBytes + dataBytes;
        header = new byte[WavCodec.HeaderBytes];
        WavCodec.WriteHeader(header, sampleRate, ChannelCount, 16, (int)Math.Min(int.MaxValue - WavCodec.HeaderBytes, dataBytes));
    }

    /// <summary>Creates a streaming Vorbis decoder over <paramref name="oggBytes"/> at <paramref name="sampleRate"/> Hz.</summary>
    public static bool TryCreate(
        Ma ma,
        byte[] oggBytes,
        int sampleRate,
        [NotNullWhen(true)] out AppOggWavStream? stream,
        out string error)
    {
        stream = null;

        if (oggBytes.Length < 4)
        {
            error = "Ogg Vorbis buffer is empty.";
            return false;
        }

        var pinned = GCHandle.Alloc(oggBytes, GCHandleType.Pinned);
        var dec = (MaDecoder*)NativeMemory.AllocZeroed((nuint)sizeof(MaDecoder));
        var config = ma.DecoderConfigInitVorbis(MaFormat.FormatS16, ChannelCount, (uint)sampleRate);
        var initResult = ma.DecoderInitMemory(pinned.AddrOfPinnedObject(), (nuint)oggBytes.Length, &config, dec);

        if (initResult != MaResult.Success)
        {
            NativeMemory.Free(dec);
            pinned.Free();
            error = AudioMixer.FormatError(initResult, "initialize Vorbis decoder");
            return false;
        }

        ulong frames = 0;
        var lenResult = ma.DecoderGetLengthInPcmFrames(dec, (nint)(&frames));

        if (lenResult != MaResult.Success || frames == 0)
        {
            ma.DecoderUninit(dec);
            NativeMemory.Free(dec);
            pinned.Free();
            error = AudioMixer.FormatError(lenResult, "query Vorbis frame count");
            return false;
        }

        stream = new(ma, pinned, dec, sampleRate, (long)frames);
        error = string.Empty;
        return true;
    }

    /// <inheritdoc />
    public long Length => totalLength;

    /// <inheritdoc />
    public long Position
    {
        get => position;
        set
        {
            var clamped = Math.Clamp(value, 0, totalLength);
            position = clamped;

            if (decoder == null)
                return;

            var targetFrame = clamped <= WavCodec.HeaderBytes ? 0L : Math.Min(totalFrames, (clamped - WavCodec.HeaderBytes) / BytesPerFrame);

            if (targetFrame != currentFrame && ma.DecoderSeekToPcmFrame(decoder, (ulong)targetFrame) == MaResult.Success)
                currentFrame = targetFrame;
        }
    }

    /// <inheritdoc />
    public bool TryRead(Span<byte> output, out int read, out string error)
    {
        error = string.Empty;
        read = 0;

        if (decoder == null || position >= totalLength)
            return true;

        if (position < WavCodec.HeaderBytes)
        {
            var hdrCount = (int)Math.Min(WavCodec.HeaderBytes - position, output.Length);
            header.AsSpan((int)position, hdrCount).CopyTo(output);
            position += hdrCount;
            read += hdrCount;
            output = output[hdrCount..];
        }

        if (output.Length == 0 || position >= totalLength)
            return true;

        var remaining = (int)Math.Min(totalLength - position, output.Length);
        var framesWanted = remaining / BytesPerFrame;

        if (framesWanted <= 0)
            return true;

        ulong framesRead = 0;
        MaResult result;

        fixed (byte* dst = output)
            result = ma.DecoderReadPcmFrames(decoder, (nint)dst, (ulong)framesWanted, (nint)(&framesRead));

        if (result != MaResult.Success && result != MaResult.AtEnd)
        {
            error = AudioMixer.FormatError(result, "decode Vorbis PCM frames");
            return false;
        }

        var bytesRead = (int)framesRead * BytesPerFrame;
        currentFrame += (long)framesRead;
        position += bytesRead;
        read += bytesRead;
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (decoder != null)
        {
            ma.DecoderUninit(decoder);
            NativeMemory.Free(decoder);
            decoder = null;
        }

        if (pinnedOgg.IsAllocated)
            pinnedOgg.Free();
    }
}

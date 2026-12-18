namespace DoomRE;

/// <summary>Live streaming seekable RIFF/WAVE <see cref="IPcmStream"/> synthesized on-demand by <see cref="Opl2Synth"/>.</summary>
public class AppOpl2WavStream(Opl2Synth synth) : IPcmStream
{
    private readonly byte[] header = BuildHeader(synth);
    private readonly long totalLength = WavCodec.HeaderBytes + (long)synth.TotalFrames * 4;
    private long position;

    /// <inheritdoc />
    public long Length => totalLength;

    /// <inheritdoc />
    public long Position
    {
        get => position;
        set
        {
            var clamped = Math.Clamp(value, 0, totalLength);

            if (clamped <= WavCodec.HeaderBytes && position > WavCodec.HeaderBytes)
                synth.Reset();

            position = clamped;
        }
    }

    /// <inheritdoc />
    public bool TryRead(Span<byte> output, out int read, out string error)
    {
        error = string.Empty;
        read = 0;

        if (position >= totalLength)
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
        var aligned = remaining & ~3;

        if (aligned <= 0)
            return true;

        synth.RenderFrames(output[..aligned]);
        position += aligned;
        read += aligned;
        return true;
    }

    /// <inheritdoc />
    public void Dispose() { }

    private static byte[] BuildHeader(Opl2Synth synth)
    {
        var bytes = new byte[WavCodec.HeaderBytes];
        WavCodec.WriteHeader(bytes, synth.SampleRate, 2, 16, synth.TotalFrames * 4);
        return bytes;
    }
}

namespace DoomRE;

/// <summary>Seekable in-memory RIFF/WAVE <see cref="IPcmStream"/> for cached DMX sound effects.</summary>
public class AppMemoryWavStream(byte[] wavBytes) : IPcmStream
{
    private long position;

    /// <inheritdoc />
    public long Length => wavBytes.Length;

    /// <inheritdoc />
    public long Position
    {
        get => position;
        set => position = Math.Clamp(value, 0, wavBytes.Length);
    }

    /// <inheritdoc />
    public bool TryRead(Span<byte> output, out int read, out string error)
    {
        error = string.Empty;
        var remaining = wavBytes.Length - (int)position;

        if (remaining <= 0)
        {
            read = 0;
            return true;
        }

        read = Math.Min(remaining, output.Length);
        wavBytes.AsSpan((int)position, read).CopyTo(output);
        position += read;
        return true;
    }

    /// <inheritdoc />
    public void Dispose() { }
}

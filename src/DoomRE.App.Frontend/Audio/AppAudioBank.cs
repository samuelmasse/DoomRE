namespace DoomRE;

/// <summary>Caches decoded DMX sound effects and computes DOOM octagonal spatial attenuation and stereo panning.</summary>
[App]
public class AppAudioBank(AppWadContent wadContent, AppRemasterAssets remaster)
{
    private const int ClippingDist = 1200;
    private const int CloseDist = 160;

    private readonly Dictionary<string, DecodedDmxSound?> sfxCache = [];

    /// <summary>Gets the number of decoded DMX sound lumps cached in memory.</summary>
    public int CachedSfxCount => sfxCache.Count;

    /// <summary>Clears cached DMX sound lumps (used when switching IWADs).</summary>
    public void Clear() => sfxCache.Clear();

    /// <summary>Looks up or decodes DMX sound lump <paramref name="lumpName"/> from the active WAD archive.</summary>
    public bool TryGetDmx(string lumpName, out DecodedDmxSound decoded)
    {
        var key = lumpName.ToUpperInvariant();

        if (sfxCache.TryGetValue(key, out var cached))
        {
            decoded = cached ?? default;
            return cached.HasValue;
        }

        var idx = wadContent.Archive.FindLump(key);

        if (idx >= 0 && DmxSoundDecoder.TryDecode(wadContent.Archive.GetBytes(idx), out var parsed))
        {
            sfxCache[key] = parsed;
            decoded = parsed;
            return true;
        }

        var extra = remaster.TryReadExtrasLump(key);

        if (extra != null && DmxSoundDecoder.TryDecode(extra, out var extraParsed))
        {
            sfxCache[key] = extraParsed;
            decoded = extraParsed;
            return true;
        }

        sfxCache[key] = null;
        decoded = default;
        return false;
    }

    /// <summary>Computes DOOM octagonal distance attenuation and stereo pan relative to the listener.</summary>
    public bool ComputeSpatialParams(
        Vec2i soundPos,
        Vec2i listenerPos,
        uint listenerAngle,
        bool openClipping,
        out float volume,
        out float pan)
    {
        var dx = Math.Abs((soundPos.X - listenerPos.X) >> 16);
        var dy = Math.Abs((soundPos.Y - listenerPos.Y) >> 16);
        var approx = dx + dy - (Math.Min(dx, dy) >> 1);

        if (!openClipping && approx > ClippingDist)
        {
            volume = 0f;
            pan = 0f;
            return false;
        }

        if (approx < CloseDist)
            volume = 1f;
        else if (openClipping && approx > ClippingDist)
            volume = 0.12f;
        else volume = Math.Clamp((ClippingDist - approx) / (float)(ClippingDist - CloseDist), 0f, 1f);

        var rad = Math.Atan2(soundPos.Y - listenerPos.Y, soundPos.X - listenerPos.X);
        var listenerRad = listenerAngle * (Math.PI * 2.0 / 4294967296.0);
        pan = Math.Clamp(-(float)Math.Sin(rad - listenerRad) * 0.85f, -1f, 1f);
        return volume > 0.005f;
    }

    /// <summary>Creates a <see cref="PcmStreamOpener"/> over an in-memory RIFF/WAVE buffer.</summary>
    public PcmStreamOpener OpenMemory(byte[] wavBytes)
    {
        bool Open([NotNullWhen(true)] out IPcmStream? stream, out string error)
        {
            stream = new AppMemoryWavStream(wavBytes);
            error = string.Empty;
            return true;
        }

        return Open;
    }

    /// <summary>Creates a <see cref="PcmStreamOpener"/> backed by a live <see cref="Opl2Synth"/> stream.</summary>
    public PcmStreamOpener OpenOpl2(WadGenMidi genMidi, MusSong song)
    {
        bool Open([NotNullWhen(true)] out IPcmStream? stream, out string error)
        {
            stream = new AppOpl2WavStream(new(genMidi, song));
            error = string.Empty;
            return true;
        }

        return Open;
    }

    /// <summary>Creates a <see cref="PcmStreamOpener"/> streaming an Ogg Vorbis payload through miniaudio's Vorbis decoder.</summary>
    public PcmStreamOpener OpenOgg(Ma ma, byte[] oggBytes, int sampleRate)
    {
        bool Open([NotNullWhen(true)] out IPcmStream? stream, out string error)
        {
            var ok = AppOggWavStream.TryCreate(ma, oggBytes, sampleRate, out var ogg, out error);
            stream = ogg;
            return ok;
        }

        return Open;
    }
}

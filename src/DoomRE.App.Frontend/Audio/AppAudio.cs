namespace DoomRE;

/// <summary>Application-scoped <see cref="AudioMixer"/> owner providing DOOM 16-channel DMX SFX and OPL2 FM music.</summary>
[App]
public class AppAudio(
    Log log,
    Ma ma,
    AppWadContent wadContent,
    AppRemasterAssets remaster,
    AppUserSettings settings,
    AppAudioBank bank)
{
    private const int SampleRate = 44100;
    private const int SfxChannelCount = 16;

    private readonly AudioVoice?[] sfxVoices = new AudioVoice?[SfxChannelCount];
    private readonly ChannelSlot[] slots = new ChannelSlot[SfxChannelCount];
    private AudioMixer? mixer;
    private AudioBus? sfxBus;
    private AudioBus? musicBus;
    private AudioVoice? musicVoice;
    private MusicState music;

    /// <summary>Gets whether the audio mixer opened successfully.</summary>
    public bool IsOpen => mixer != null;
    /// <summary>Gets the currently playing MUS/MIDI lump name, or null when silent.</summary>
    public string? ActiveMusicLump => music.Lump;
    /// <summary>Gets a short label describing the active music backend (<c>IDKFA</c>, <c>SC-55</c>, or <c>OPL2</c>).</summary>
    public string ActiveMusicBackend => music.Backend ?? "OPL2";
    /// <summary>Gets the number of decoded DMX sound lumps cached in memory.</summary>
    public int CachedSfxCount => bank.CachedSfxCount;

    /// <summary>Counts how many of the 16 SFX channels are actively playing.</summary>
    public int CountActiveSfxChannels()
    {
        var count = 0;

        for (var i = 0; i < SfxChannelCount; i++)
        {
            if (slots[i].Active && sfxVoices[i] != null && sfxVoices[i]!.IsPlaying)
                count++;
        }

        return count;
    }

    /// <summary>Opens the miniaudio mixer, sub-mix buses, and pooled voice array.</summary>
    public void Open()
    {
        if (mixer != null)
            return;

        mixer = new(ma, SampleRate, 2);

        if (!mixer.TryOpen(out var error))
        {
            log.Warn($"Audio disabled: {error}");
            mixer.Dispose();
            mixer = null;
            return;
        }

        sfxBus = mixer.CreateBus();
        musicBus = mixer.CreateBus();
        musicVoice = mixer.CreateVoice();

        for (var i = 0; i < SfxChannelCount; i++)
            sfxVoices[i] = mixer.CreateVoice();

        SyncBusVolumes();
    }

    /// <summary>Clears decoded DMX cache and stops all active audio (used when switching IWADs).</summary>
    public void ResetForIwadSwitch()
    {
        StopAll();
        bank.Clear();
    }

    /// <summary>Stops all active SFX channels and background music.</summary>
    public void StopAll()
    {
        musicVoice?.Stop();
        music = default;

        for (var i = 0; i < SfxChannelCount; i++)
        {
            sfxVoices[i]?.Stop();
            slots[i] = default;
        }
    }

    /// <summary>Syncs user volumes and advances offline/silent mixing lockstep with frame delta.</summary>
    public void Update(double deltaSeconds)
    {
        if (mixer == null)
            return;

        SyncBusVolumes();
        mixer.Advance(deltaSeconds);
    }

    /// <summary>Plays a non-spatial global or UI sound effect lump (for example <c>DSSWTCHN</c>).</summary>
    public void PlayGlobalSfx(string lumpName, int priority) =>
        PlaySpatialSfx(lumpName, -1, Vec2i.Zero, Vec2i.Zero, 0u, priority, false, false, 1f);

    /// <summary>Plays a DOOM spatial sound effect with octagonal attenuation, stereo pan, and priority/origin eviction.</summary>
    public void PlaySpatialSfx(
        string lumpName,
        int originKey,
        Vec2i soundPos,
        Vec2i listenerPos,
        uint listenerAngle,
        int priority,
        bool openClipping,
        bool isSpatial,
        float pitch)
    {
        if (mixer == null || sfxBus == null || !wadContent.IsLoaded)
            return;

        var vol = 1f;
        var pan = 0f;

        if (isSpatial && !bank.ComputeSpatialParams(soundPos, listenerPos, listenerAngle, openClipping, out vol, out pan))
            return;

        if (!bank.TryGetDmx(lumpName, out var decoded))
            return;

        var channel = AllocateChannel(originKey, priority);

        if (channel < 0)
            return;

        var voice = sfxVoices[channel]!;
        var opts = new AudioPlayOptions(vol, pan, pitch, false, 0, decoded.FrameCount, false, sfxBus);

        if (voice.TryPlay(bank.OpenMemory(decoded.WavBytes), opts, out _))
            slots[channel] = new(true, originKey, priority, isSpatial, openClipping, soundPos);
    }

    /// <summary>Updates attenuation and stereo panning for all currently playing spatial channels.</summary>
    public void UpdateSpatialChannels(Vec2i listenerPos, uint listenerAngle, Func<int, Vec2i?> resolveOrigin)
    {
        if (mixer == null)
            return;

        for (var i = 0; i < SfxChannelCount; i++)
        {
            if (!slots[i].Active)
                continue;

            var voice = sfxVoices[i]!;

            if (!voice.IsPlaying)
            {
                slots[i].Active = false;
                continue;
            }

            if (!slots[i].Spatial)
                continue;

            var resolved = slots[i].OriginKey >= 0 ? resolveOrigin(slots[i].OriginKey) : null;
            var pos = resolved ?? slots[i].LastPos;
            slots[i].LastPos = pos;

            if (!bank.ComputeSpatialParams(pos, listenerPos, listenerAngle, slots[i].OpenClipping, out var vol, out var pan))
            {
                voice.Stop();
                slots[i].Active = false;
                continue;
            }

            voice.SetVolume(vol);
            voice.SetPan(pan);
        }
    }

    /// <summary>Starts playing a WAD music lump via remastered Ogg Vorbis (IDKFA / SC-55) or OPL2 FM synthesis.</summary>
    public void PlayMusic(string lumpName, bool loop)
    {
        if (mixer == null || musicBus == null || musicVoice == null || !wadContent.IsLoaded)
            return;

        var key = lumpName.ToUpperInvariant();
        var idx = wadContent.Archive.FindLump(key);

        if (idx < 0)
            return;

        var rawBytes = wadContent.Archive.GetBytes(idx);

        if (TryPlayRemasterOgg(key, rawBytes, loop))
            return;

        var oplToken = $"OPL2:{key}";

        if (IsPlayingTrack(key, oplToken))
            return;

        var genMidi = wadContent.GenMidi;

        if (genMidi == null || !MusEventParser.TryParse(rawBytes, out var song))
            return;

        musicVoice.TryPlay(bank.OpenOpl2(genMidi, song), new(1f, 0f, 1f, loop, 0, 0, false, musicBus), out _);
        music = new(key, oplToken, "OPL2", loop);
    }

    private bool TryPlayRemasterOgg(string key, ReadOnlySpan<byte> rawBytes, bool loop)
    {
        var (useOgg, preferRemix) = ResolveEffectiveMusicSource();

        if (!useOgg || !remaster.TryResolveMusicOgg(rawBytes, preferRemix, out var oggBytes, out var gain, out var oggLump))
            return false;

        var token = $"OGG:{oggLump}";

        if (IsPlayingTrack(key, token))
            return true;

        var vol = Math.Clamp(gain * 0.72f, 0.25f, 1.5f);

        if (!musicVoice!.TryPlay(bank.OpenOgg(ma, oggBytes, SampleRate), new(vol, 0f, 1f, loop, 0, 0, false, musicBus), out _))
            return false;

        var backend = oggLump.StartsWith("H_", StringComparison.OrdinalIgnoreCase) ? "IDKFA" : "SC-55";
        music = new(key, token, backend, loop);
        return true;
    }

    private bool IsPlayingTrack(string key, string token) =>
        string.Equals(music.Lump, key, StringComparison.Ordinal)
        && string.Equals(music.Token, token, StringComparison.Ordinal)
        && musicVoice!.IsPlaying;

    /// <summary>Re-evaluates the active track after a renderer (<c>F5</c>) or soundtrack mode switch.</summary>
    public void RefreshActiveMusic()
    {
        if (!string.IsNullOrEmpty(music.Lump))
            PlayMusic(music.Lump, music.Loop);
    }

    /// <summary>Stops background music immediately.</summary>
    public void StopMusic()
    {
        musicVoice?.Stop();
        music = default;
    }

    /// <summary>Disposes all voices, buses, and the miniaudio mixer in strict child-before-parent order.</summary>
    public void Dispose()
    {
        musicVoice?.Dispose();
        musicVoice = null;

        for (var i = 0; i < SfxChannelCount; i++)
        {
            sfxVoices[i]?.Dispose();
            sfxVoices[i] = null;
            slots[i] = default;
        }

        sfxBus?.Dispose();
        sfxBus = null;
        musicBus?.Dispose();
        musicBus = null;
        mixer?.Dispose();
        mixer = null;
        music = default;
    }

    private (bool UseOgg, bool PreferRemix) ResolveEffectiveMusicSource() => settings.MusicMode switch
    {
        DoomMusicMode.Remix => (remaster.HasExtrasMusic, true),
        DoomMusicMode.Midi => (remaster.HasExtrasMusic, false),
        DoomMusicMode.Opl2 => (false, false),
        _ => (settings.RenderMode == DoomRenderMode.Modern && remaster.HasExtrasMusic, true),
    };

    private void SyncBusVolumes()
    {
        sfxBus?.SetVolume(settings.SfxVolume / (float)AppUserSettings.MaxVolume);
        musicBus?.SetVolume(settings.MusicVolume / (float)AppUserSettings.MaxVolume * 0.7f);
    }

    private int AllocateChannel(int originKey, int priority)
    {
        if (originKey >= 0)
        {
            for (var i = 0; i < SfxChannelCount; i++)
            {
                if (slots[i].Active && slots[i].OriginKey == originKey)
                {
                    sfxVoices[i]?.Stop();
                    slots[i].Active = false;
                    return i;
                }
            }
        }

        for (var i = 0; i < SfxChannelCount; i++)
        {
            if (!slots[i].Active || !sfxVoices[i]!.IsPlaying)
            {
                slots[i].Active = false;
                return i;
            }
        }

        var lowest = -1;
        var lowestPriority = priority;

        for (var i = 0; i < SfxChannelCount; i++)
        {
            if (slots[i].Priority >= lowestPriority)
            {
                lowestPriority = slots[i].Priority;
                lowest = i;
            }
        }

        if (lowest >= 0)
        {
            sfxVoices[lowest]?.Stop();
            slots[lowest].Active = false;
        }

        return lowest;
    }

    private readonly record struct MusicState(string? Lump, string? Token, string? Backend, bool Loop);

    private struct ChannelSlot(bool active, int originKey, int priority, bool spatial, bool openClipping, Vec2i lastPos)
    {
        public bool Active = active;
        public int OriginKey = originKey;
        public int Priority = priority;
        public bool Spatial = spatial;
        public bool OpenClipping = openClipping;
        public Vec2i LastPos = lastPos;
    }
}

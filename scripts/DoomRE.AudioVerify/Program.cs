var config = new ConfigBuilder()
    .WithDescription("Verify DoomRE DMX decoding, OPL2 synthesis, remaster Ogg/SFX, and offline AudioMixer output.")
    .WithEnvPrefix("DOOMRE")
    .Add<RootGameDataConfig>()
    .Build(args);

if (config.Handled)
{
    if (config.OutputText != null)
        Console.Write(config.OutputText);

    if (config.ErrorMessage != null)
        Console.Error.WriteLine(config.ErrorMessage);

    return config.ExitCode;
}

var installation = new AppInstallation(new GameUserPaths("DoomRE"), config.Get<RootGameDataConfig>());
var iwads = installation.DiscoverClassicIwads();

if (iwads.Count == 0)
{
    Console.Error.WriteLine(
        "No classic DOOM IWADs found. Install DOOM + DOOM II on Steam, copy IWADs into "
        + "Documents/My Games/DoomRE/GameData, pass --game-data, or set DOOMRE_GAME_DATA.");
    return 1;
}

var verifiedTracks = 0;
var verifiedSfx = 0;

foreach (var iwad in iwads)
{
    var archive = WadArchive.Load(iwad.FullPath, []);
    var identity = WadGameIdentity.Detect(archive);
    var genMidi = WadGenMidi.TryLoad(archive);

    if (genMidi == null)
    {
        Console.Error.WriteLine($"FAIL {iwad.FileName}: missing GENMIDI lump.");
        return 1;
    }

    var sfxCount = VerifyAllDmx(archive);
    verifiedSfx += sfxCount;

    var trackName = identity.Mode == DoomGameMode.Commercial ? "D_RUNNIN" : "D_E1M1";
    var (rms, peak, dc) = VerifyOfflineMix(archive, genMidi, trackName, "DSPISTOL");

    if (verifiedTracks == 0)
        VerifyPitchAndLoop(genMidi);

    verifiedTracks++;
    Console.WriteLine($"PASS {iwad.FileName} ({identity.DisplayName}): {sfxCount} DMX SFX decoded, " +
        $"44.1kHz resampled OPL2+SFX '{trackName}' RMS={rms:F4} Peak={peak:F4} DC={dc:F5}");
}

Console.WriteLine($"AudioVerify complete: {verifiedTracks} IWADs, {verifiedSfx} total DMX sounds verified with offline AudioMixer.");
VerifyRemasterExtras(installation, iwads);
return 0;

static int VerifyAllDmx(WadArchive archive)
{
    var count = 0;

    for (var i = 0; i < archive.LumpCount; i++)
    {
        var entry = archive.GetEntry(i);

        if (!entry.Name.StartsWith("DS", StringComparison.Ordinal) || entry.Size <= 8)
            continue;

        if (!DmxSoundDecoder.TryDecode(archive.GetBytes(i), out var decoded) || decoded.FrameCount <= 0)
            throw new InvalidOperationException($"Failed to decode DMX sound lump '{entry.Name}'.");

        count++;
    }

    if (count < 50)
        throw new InvalidOperationException($"Expected at least 50 DMX SFX lumps, found {count}.");

    return count;
}

static (float Rms, float Peak, float Dc) VerifyOfflineMix(WadArchive archive, WadGenMidi genMidi, string musicLump, string sfxLump)
{
    if (!MusEventParser.TryParse(archive.GetBytes(archive.GetLump(musicLump)), out var song))
        throw new InvalidOperationException($"Failed to parse MUS lump '{musicLump}'.");

    if (!DmxSoundDecoder.TryDecode(archive.GetBytes(archive.GetLump(sfxLump)), out var sfx))
        throw new InvalidOperationException($"Failed to decode SFX lump '{sfxLump}'.");

    const int mixerRate = 44100;
    using var mixer = new AudioMixer(new OfflineMa(new MaBackend()), mixerRate, 2);
    mixer.Open();
    using var musicBus = mixer.CreateBus();
    using var sfxBus = mixer.CreateBus();
    using var musicVoice = mixer.CreateVoice();
    using var sfxVoice = mixer.CreateVoice();
    var synth = new Opl2Synth(genMidi, song);

    bool OpenMusic([NotNullWhen(true)] out IPcmStream? stream, out string error)
    {
        stream = new AppOpl2WavStream(synth);
        error = string.Empty;
        return true;
    }

    bool OpenSfx([NotNullWhen(true)] out IPcmStream? stream, out string error)
    {
        stream = new AppMemoryWavStream(sfx.WavBytes);
        error = string.Empty;
        return true;
    }

    musicVoice.Play(OpenMusic, new(0.8f, 0f, 1f, true, 0, 0, null, musicBus));
    sfxVoice.Play(OpenSfx, new(0.9f, -0.25f, 1f, false, 0, sfx.FrameCount, null, sfxBus));

    var samples = new float[mixerRate * 2 * 2];
    mixer.Render(samples);

    if (mixer.Failure != null)
        throw new InvalidOperationException($"AudioMixer recorded VFS failure: {mixer.Failure}");

    return AnalyzeMixSamples(samples, musicLump);
}

static (float Rms, float Peak, float Dc) AnalyzeMixSamples(float[] samples, string musicLump)
{
    var sumSq = 0.0;
    var sum = 0.0;
    var peak = 0f;

    foreach (var v in samples)
    {
        if (!float.IsFinite(v))
            throw new InvalidOperationException($"Non-finite PCM sample produced while mixing '{musicLump}'.");

        var abs = MathF.Abs(v);

        if (abs > peak)
            peak = abs;

        sum += v;
        sumSq += v * v;
    }

    var rms = (float)Math.Sqrt(sumSq / samples.Length);
    var dc = (float)(sum / samples.Length);

    if (rms < 0.005f || peak < 0.02f)
        throw new InvalidOperationException($"Offline mix for '{musicLump}' was unexpectedly silent (RMS={rms:F5}, Peak={peak:F5}).");

    if (MathF.Abs(dc) > 0.02f)
        throw new InvalidOperationException($"Excessive DC offset in '{musicLump}': DC={dc:F5}.");

    return (rms, peak, dc);
}

static void VerifyPitchAndLoop(WadGenMidi genMidi)
{
    MusEvent[] a4Events =
    [
        new(0, MusEventKind.Controller, 0, 0, 0),
        new(0, MusEventKind.Controller, 0, 3, 127),
        new(0, MusEventKind.NoteOn, 0, 69, 127),
        new(140, MusEventKind.NoteOff, 0, 69, 0),
    ];
    var song = new MusSong(a4Events, 140, 140);
    const int mixerRate = 44100;
    using var mixer = new AudioMixer(new OfflineMa(new MaBackend()), mixerRate, 2);
    mixer.Open();
    using var bus = mixer.CreateBus();
    using var voice = mixer.CreateVoice();
    var synth = new Opl2Synth(genMidi, song);

    bool OpenA4([NotNullWhen(true)] out IPcmStream? stream, out string error)
    {
        stream = new AppOpl2WavStream(synth);
        error = string.Empty;
        return true;
    }

    voice.Play(OpenA4, new(1f, 0f, 1f, true, 0, 0, null, bus));
    var buf = new float[mixerRate * 2 * 2];
    mixer.Render(buf);

    var peakHz = FindDominantHz(buf, mixerRate, 2000, 16384);
    var loopPeakHz = FindDominantHz(buf, mixerRate, mixerRate + 2000, 16384);

    if (Math.Abs(peakHz - 440.0) > 6.0 || Math.Abs(loopPeakHz - 440.0) > 6.0)
        throw new InvalidOperationException(
            $"OPL2 A4 pitch/loop mismatch: pass1={peakHz:F1} Hz, pass2={loopPeakHz:F1} Hz (expected 440.0 Hz).");

    Console.WriteLine($"PASS OPL2 Pitch & Loop Check: A4 pass1={peakHz:F1} Hz, pass2(looped)={loopPeakHz:F1} Hz (target 440.0 Hz)");
}

static double FindDominantHz(float[] stereo, int sampleRate, int startFrame, int count)
{
    var bestHz = 0.0;
    var bestMag = -1.0;

    for (var hz = 100.0; hz <= 1200.0; hz += 2.0)
    {
        var w = 2.0 * Math.PI * hz / sampleRate;
        var re = 0.0;
        var im = 0.0;

        for (var i = 0; i < count; i++)
        {
            var s = stereo[(startFrame + i) * 2];
            re += s * Math.Cos(w * i);
            im += s * Math.Sin(w * i);
        }

        var mag = re * re + im * im;

        if (mag > bestMag)
        {
            bestMag = mag;
            bestHz = hz;
        }
    }

    return bestHz;
}

static void VerifyRemasterExtras(AppInstallation installation, List<AppDiscoveredWad> iwads)
{
    var doomIwad = iwads.FirstOrDefault(w => w.FileName.Equals("DOOM.WAD", StringComparison.OrdinalIgnoreCase));

    if (doomIwad == default)
        return;

    var wadContent = new AppWadContent();
    wadContent.Load(doomIwad.FullPath, []);
    var remaster = new AppRemasterAssets(installation, wadContent);
    remaster.InitializeExtras();
    remaster.ReloadForActiveWad();

    if (!remaster.HasExtrasMusic)
    {
        Console.WriteLine("SKIP Remaster Extras: extras.wad not installed.");
        return;
    }

    var musBytes = wadContent.Archive.GetBytes(wadContent.Archive.GetLump("D_E1M1"));
    VerifyRemasterOgg(remaster, musBytes, true, "H_E1M1");
    VerifyRemasterOgg(remaster, musBytes, false, "O_E1M1");

    var secret = remaster.TryReadExtrasLump("DSSECRET");

    if (secret == null || !DmxSoundDecoder.TryDecode(secret, out var decodedSecret) || decodedSecret.FrameCount <= 0)
        throw new InvalidOperationException("Failed to decode DSSECRET from extras.wad.");

    Console.WriteLine(
        $"PASS Remaster Extras: IDKFA + SC-55 Ogg Vorbis streamed via miniaudio, "
        + $"DSSECRET ({decodedSecret.FrameCount} frames), {remaster.WidescreenPatches.Count} widescreen patches.");
}

static void VerifyRemasterOgg(AppRemasterAssets remaster, ReadOnlySpan<byte> musBytes, bool preferRemix, string expectedLump)
{
    if (!remaster.TryResolveMusicOgg(musBytes, preferRemix, out var oggBytes, out var gain, out var resolved)
        || !resolved.Equals(expectedLump, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"Expected TRAKINFO resolution '{expectedLump}', got '{resolved}'.");

    const int mixerRate = 44100;
    Ma ma = new OfflineMa(new MaBackend());
    using var mixer = new AudioMixer(ma, mixerRate, 2);
    mixer.Open();
    using var bus = mixer.CreateBus();
    using var voice = mixer.CreateVoice();

    bool OpenOgg([NotNullWhen(true)] out IPcmStream? stream, out string error)
    {
        var ok = AppOggWavStream.TryCreate(ma, oggBytes, mixerRate, out var ogg, out error);
        stream = ogg;
        return ok;
    }

    voice.Play(OpenOgg, new(Math.Clamp(gain * 0.72f, 0.25f, 1.5f), 0f, 1f, true, 0, 0, null, bus));
    var samples = new float[mixerRate * 2 * 2];
    mixer.Render(samples);

    if (mixer.Failure != null)
        throw new InvalidOperationException($"Ogg Vorbis VFS failure for '{resolved}': {mixer.Failure}");

    var (rms, peak, dc) = AnalyzeMixSamples(samples, resolved);
    Console.WriteLine($"PASS Remaster OGG '{resolved}' (gain={gain:F1}): RMS={rms:F4} Peak={peak:F4} DC={dc:F5}");
}

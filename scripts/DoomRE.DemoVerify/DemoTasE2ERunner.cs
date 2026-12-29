namespace DoomRE;

/// <summary>Orchestrates full-game DSDA TAS E2E verification (headless simulation and optional live Vulkan client timedemo).</summary>
public class DemoTasE2ERunner(DemoTraceVerifier verifier, AppGameCatalog catalog)
{
    /// <summary>Resolves the local TAS cache directory from CLI/config overrides or default <c>out/tas</c>.</summary>
    public static string ResolveTasDir(string? explicitDir, string? configuredTasDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir.Trim());

        if (!string.IsNullOrWhiteSpace(configuredTasDir))
            return Path.GetFullPath(configuredTasDir.Trim());

        return Path.GetFullPath(Path.Combine("out", "tas"));
    }

    /// <summary>Runs a single arbitrary TAS <c>.lmp</c> file against <paramref name="iwadPath"/> and checks minimum cleared maps.</summary>
    public int RunSingle(string iwadPath, string demoPath, int expectedMapsCleared, RootGameDataConfig gameData)
    {
        var (scopes, app, wad) = DemoTraceVerifier.CreateHeadlessApp(iwadPath, gameData);

        try
        {
            var sw = Stopwatch.StartNew();
            var demo = DemoTraceVerifier.LoadDemo(wad, demoPath);
            var res = verifier.Run(scopes, app, wad, catalog, demo);
            var f = res.FinalTrace;
            Console.WriteLine(
                $"TAS {Path.GetFileName(demoPath)}: {res.MapsCleared} maps cleared ({string.Join(" -> ", res.VisitedMaps)}), " +
                $"{res.Tics} tics in {sw.ElapsedMilliseconds} ms, finales={res.FinalesEntered}, " +
                $"end=gs{f.GameState} E{f.Episode}M{f.Map} hp={f.Health} rng={f.RngIndex}.");

            if (expectedMapsCleared > 0 && res.MapsCleared < expectedMapsCleared)
            {
                Console.Error.WriteLine($"FAIL: expected at least {expectedMapsCleared} maps cleared, got {res.MapsCleared}.");
                return 1;
            }

            return 0;
        }
        finally
        {
            scopes.End(app);
        }
    }

    /// <summary>Verifies cached DSDA full-game TASes in <paramref name="tasDir"/>, fetching missing files when requested.</summary>
    public int RunSuite(
        IReadOnlyList<AppDiscoveredWad> iwads,
        string tasDir,
        bool fetch,
        bool requireAll,
        bool runClient,
        RootGameDataConfig gameData)
    {
        var verified = 0;
        var totalMaps = 0;
        var totalTics = 0;
        var failed = 0;

        foreach (var spec in DemoGoldenCatalog.TasSuite)
        {
            var iwad = iwads.FirstOrDefault(w => string.Equals(w.FileName, spec.IwadFileName, StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrEmpty(iwad.FullPath))
                continue;

            var lmpPath = Path.Combine(tasDir, spec.FileName);

            if (!File.Exists(lmpPath) && fetch)
                FetchTasDemo(spec, tasDir, lmpPath);

            if (!File.Exists(lmpPath))
            {
                if (requireAll)
                {
                    Console.Error.WriteLine($"MISSING {spec.FileName} in '{tasDir}' (pass --fetch to download from DSDA).");
                    failed++;
                }

                continue;
            }

            if (VerifySpec(spec, iwad.FullPath, lmpPath, runClient, gameData, out var res))
            {
                verified++;
                totalMaps += res.MapsCleared;
                totalTics += res.Tics;
            }
            else failed++;
        }

        if (verified > 0)
            Console.WriteLine(
                $"TAS E2E complete: {verified}/{DemoGoldenCatalog.TasSuite.Count} full-game TASes passed " +
                $"({totalMaps} maps cleared, {totalTics} tics bit-exact to vanilla v1.9).");
        else if (!requireAll)
            Console.WriteLine(
                $"No local DSDA TAS demos cached in '{tasDir}' (run `--e2e --fetch` to download and verify all 6 full-game runs).");

        return failed == 0 ? 0 : 1;
    }

    private bool VerifySpec(
        DemoTasSpec spec,
        string iwadPath,
        string lmpPath,
        bool runClient,
        RootGameDataConfig gameData,
        out DemoCampaignResult result)
    {
        var (scopes, app, wad) = DemoTraceVerifier.CreateHeadlessApp(iwadPath, gameData);

        try
        {
            var sw = Stopwatch.StartNew();
            var demo = DemoTraceVerifier.LoadDemo(wad, lmpPath);
            result = verifier.Run(scopes, app, wad, catalog, demo);

            if (!spec.Expected.Matches(result))
            {
                Console.Error.WriteLine($"FAIL {spec.Name} ({spec.FileName}):");
                Console.Error.WriteLine($"  Actual:   tics={result.Tics} maps={result.MapsCleared} trace={result.FinalTrace}");
                Console.Error.WriteLine($"  Expected: {spec.Expected}");
                return false;
            }

            Console.WriteLine(
                $"PASS {spec.Name}: {result.MapsCleared} maps cleared, {result.Tics} tics, {result.FinalesEntered} finales, " +
                $"vanilla v1.9 bit-exact ({sw.ElapsedMilliseconds} ms).");
            return !runClient || VerifyLiveClient(spec, iwadPath, lmpPath);
        }
        finally
        {
            scopes.End(app);
        }
    }

    private static bool VerifyLiveClient(DemoTasSpec spec, string iwadPath, string lmpPath)
    {
        var devExe = ResolveClientExecutable();

        if (devExe == null)
        {
            Console.Error.WriteLine("FAIL --client: could not find built DoomRE.Dev.exe or DoomRE.exe in bin/.");
            return false;
        }

        var exp = spec.Expected;
        var sw = Stopwatch.StartNew();
        using var proc = Process.Start(CreateClientStartInfo(devExe, iwadPath, lmpPath))
            ?? throw new InvalidOperationException($"Failed to launch '{devExe}'.");
        var outTask = proc.StandardOutput.ReadToEndAsync();
        var errTask = proc.StandardError.ReadToEndAsync();
        var batches = (exp.Tics / 64 + 160) / 5 + 8;

        for (var i = 0; i < batches; i++)
        {
            proc.StandardInput.WriteLine("step 0.016");
            proc.StandardInput.WriteLine("updates 4 0.016 0 0");
        }

        proc.StandardInput.WriteLine("quit");
        proc.StandardInput.Close();
        Task.WaitAll(outTask, errTask);
        proc.WaitForExit();
        var combined = outTask.Result + "\n" + errTask.Result;

        var expectedMarker = $"DEMO_COMPLETE E{exp.Episode}M{exp.Map} state={(DoomGameState)exp.GameState} " +
            $"tics={exp.Tics} hp={exp.Health} kills={exp.Kills} rng={exp.RngIndex}";
        var hasError = combined.Contains("[ERROR]", StringComparison.Ordinal)
            || combined.Contains("Validation Error", StringComparison.OrdinalIgnoreCase);

        if (proc.ExitCode != 0 || hasError || !combined.Contains(expectedMarker, StringComparison.Ordinal))
        {
            Console.Error.WriteLine($"FAIL CLIENT {spec.Name}: exit={proc.ExitCode}, hasError={hasError}, missing='{expectedMarker}'.");
            Console.Error.WriteLine(combined);
            return false;
        }

        Console.WriteLine(
            $"PASS CLIENT {spec.Name}: Vulkan timedemo ({batches} rendered frames) completed cleanly in {sw.Elapsed.TotalSeconds:F1}s.");
        return true;
    }

    private static ProcessStartInfo CreateClientStartInfo(string devExe, string iwadPath, string lmpPath)
    {
        var psi = new ProcessStartInfo(devExe)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["ALVORKIT_WINDOWING_AGENT"] = "1";
        psi.Environment["ALVORKIT_AUDIO_SILENT"] = "1";
        psi.ArgumentList.Add("--iwad");
        psi.ArgumentList.Add(iwadPath);
        psi.ArgumentList.Add("--time-demo");
        psi.ArgumentList.Add(lmpPath);
        psi.ArgumentList.Add("--demo-speed");
        psi.ArgumentList.Add("64");
        return psi;
    }

    private static string? ResolveClientExecutable()
    {
        var binRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", ".."));
        var devName = OperatingSystem.IsWindows() ? "DoomRE.Dev.exe" : "DoomRE.Dev";
        var appName = OperatingSystem.IsWindows() ? "DoomRE.exe" : "DoomRE";
        ReadOnlySpan<string> candidates =
        [
            Path.Combine("bin", "DoomRE.Dev", "Release", devName),
            Path.Combine("bin", "DoomRE", "Release", appName),
            Path.Combine(binRoot, "DoomRE.Dev", "Release", devName),
            Path.Combine(binRoot, "DoomRE", "Release", appName),
            Path.Combine("bin", "DoomRE.Dev", "Debug", devName),
            Path.Combine("bin", "DoomRE", "Debug", appName),
        ];

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return Path.GetFullPath(path);
        }

        return null;
    }

    private static void FetchTasDemo(DemoTasSpec spec, string tasDir, string targetPath)
    {
        Directory.CreateDirectory(tasDir);
        Console.WriteLine($"Fetching {spec.FileName} from {spec.ArchiveUrl}...");

        using var client = new HttpClient();
        var zipBytes = client.GetByteArrayAsync(spec.ArchiveUrl).GetAwaiter().GetResult();
        using var ms = new MemoryStream(zipBytes);
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

        foreach (var entry in zip.Entries)
        {
            if (string.Equals(Path.GetFileName(entry.FullName), spec.FileName, StringComparison.OrdinalIgnoreCase))
            {
                using var src = entry.Open();
                using var dst = File.Create(targetPath);
                src.CopyTo(dst);
                return;
            }
        }

        throw new InvalidOperationException($"Archive '{spec.ArchiveUrl}' did not contain '{spec.FileName}'.");
    }
}

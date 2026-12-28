namespace DoomRE;

/// <summary>Releases pure application services and optionally renders the classic <c>ENDOOM</c> exit screen.</summary>
[AppLoader]
public class AppUnloader(Log log, AppWadContent wadContent, AppLaunchOptions options)
{
    /// <summary>Runs pure application teardown and prints <c>ENDOOM</c> when exiting an interactive terminal session.</summary>
    public void Run()
    {
        log.Info("DoomRE app scope unloaded.");

        if (!wadContent.IsLoaded)
            return;

        // portable-env-allow: AlvorKit headless windowing agent harness signal
        var headlessAgent = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ALVORKIT_WINDOWING_AGENT"));
        var interactive = !Console.IsOutputRedirected && !headlessAgent && !options.TimeDemo;

        if (!options.ShowEndoom && !interactive)
            return;

        var endoom = WadEndoom.TryLoad(wadContent.Archive);

        if (endoom != null)
            Console.Write(endoom.FormatAnsi());
    }
}

var repositoryRoot = FindRepositoryRoot(AppContext.BaseDirectory)
    ?? FindRepositoryRoot(Environment.CurrentDirectory)
    ?? throw new InvalidOperationException("Could not locate DoomRE repository root.");

string[] defaultRuntimes = ["win-x64", "linux-x64", "osx-arm64"];
var runtimes = args.Length > 0 ? args : defaultRuntimes;
var distDirectory = Path.Combine(repositoryRoot, "dist");

if (args.Length == 0 && Directory.Exists(distDirectory))
{
    Console.WriteLine($"Cleaning {distDirectory}");
    Directory.Delete(distDirectory, recursive: true);
}

var outputs = new List<string>();

foreach (var runtime in runtimes)
    outputs.Add(Publish(repositoryRoot, runtime));

Console.WriteLine("Packaged standalone DoomRE binaries:");

foreach (var output in outputs)
{
    var sizeMb = File.Exists(output) ? new FileInfo(output).Length / (1024.0 * 1024.0) : 0.0;
    Console.WriteLine($"  -> {output} ({sizeMb:F1} MB)");
}

static string Publish(string repositoryRoot, string runtime)
{
    var projectDirectory = Path.Combine(repositoryRoot, "src", "DoomRE");
    var outputDirectory = Path.Combine(repositoryRoot, "dist", runtime);

    if (Directory.Exists(outputDirectory))
        Directory.Delete(outputDirectory, recursive: true);

    Console.WriteLine($"Publishing DoomRE for {runtime}...");
    RunProcess(
        new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = repositoryRoot,
            ArgumentList =
            {
                "publish",
                projectDirectory,
                "-c",
                "Release",
                "--self-contained",
                "-p:PublishSingleFile=true",
                "-p:PublishDocumentationFiles=false",
                "-p:IncludeNativeLibrariesForSelfExtract=true",
                "-p:DebugType=embedded",
                "-r",
                runtime,
                "-o",
                outputDirectory,
            },
        },
        $"Failed to publish DoomRE for {runtime}");

    var extension = runtime.StartsWith("win", StringComparison.OrdinalIgnoreCase) ? ".exe" : "";
    return Path.Combine(outputDirectory, $"DoomRE{extension}");
}

static string? FindRepositoryRoot(string start)
{
    var current = new DirectoryInfo(Path.GetFullPath(start));

    while (current != null)
    {
        if (Directory.Exists(Path.Combine(current.FullName, ".git")) || File.Exists(Path.Combine(current.FullName, ".git")))
            return current.FullName;

        current = current.Parent;
    }

    return null;
}

static void RunProcess(ProcessStartInfo startInfo, string failureMessage)
{
    using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException($"Failed to start {startInfo.FileName}.");
    process.WaitForExit();

    if (process.ExitCode != 0)
        throw new InvalidOperationException($"{failureMessage}. Exit code: {process.ExitCode}.");
}

namespace DoomRE;

/// <summary>Configuration options and positional arguments for single-TAS verification in <c>DoomRE.DemoVerify</c>.</summary>
public record DemoVerifyTasConfig
{
    /// <summary>Gets whether to verify a single external TAS <c>.lmp</c> demo using positional arguments.</summary>
    [ConfigOption("Verify a single TAS demo using positional <iwad> <demo> [expected-maps].")]
    public bool Tas { get; init; }

    /// <summary>Gets the minimum number of cleared maps expected in <c>--tas</c> mode.</summary>
    [ConfigOption("Minimum expected cleared maps for --tas mode.")]
    public int ExpectMaps { get; init; }

    /// <summary>Gets the IWAD path or filename for <c>--tas</c> mode.</summary>
    [ConfigArgument("IWAD path or filename for --tas mode.", Order = 0)]
    public string? Iwad { get; init; }

    /// <summary>Gets the demo <c>.lmp</c> file path or lump name for <c>--tas</c> mode.</summary>
    [ConfigArgument("Demo .lmp path or lump name for --tas mode.", Order = 1)]
    public string? Demo { get; init; }

    /// <summary>Gets an optional positional minimum expected cleared map count for <c>--tas</c> mode.</summary>
    [ConfigArgument("Optional minimum expected cleared maps for --tas mode.", Order = 2)]
    public int? ExpectedMaps { get; init; }
}

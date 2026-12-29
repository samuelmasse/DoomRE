namespace DoomRE;

/// <summary>Configuration options for <c>DoomRE.DemoVerify</c> DSDA TAS E2E suite execution.</summary>
public record DemoVerifyE2eConfig
{
    /// <summary>Gets whether to run the full 6-demo DSDA TAS E2E suite.</summary>
    [ConfigOption("Run the full 6-demo DSDA TAS E2E suite.")]
    public bool E2e { get; init; }

    /// <summary>Gets whether to download missing DSDA TAS demos before running <c>--e2e</c>.</summary>
    [ConfigOption("Fetch missing DSDA TAS demos from archive URLs before running --e2e.")]
    public bool Fetch { get; init; }

    /// <summary>Gets whether to also verify each TAS through the live Vulkan client during <c>--e2e</c>.</summary>
    [ConfigOption("Also verify each TAS through the offscreen Vulkan client (--e2e).")]
    public bool Client { get; init; }

    /// <summary>Gets an explicit override directory containing cached DSDA <c>.lmp</c> TAS demos.</summary>
    [ConfigOption("Directory containing cached DSDA .lmp TAS demos (defaults to out/tas).")]
    public string? Dir { get; init; }

    /// <summary>Gets the default TAS cache directory override (<c>DOOMRE_TAS_DIR</c>).</summary>
    [ConfigOption("Default directory containing cached DSDA .lmp TAS demos when --dir is omitted.")]
    public string? TasDir { get; init; }
}

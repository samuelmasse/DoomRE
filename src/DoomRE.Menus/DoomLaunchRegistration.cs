namespace DoomRE;

/// <summary>Shared configuration schema registration for DoomRE Release and <c>.Dev</c> launchers.</summary>
public static class DoomLaunchRegistration
{
    /// <summary>Canonical game name for <c>Documents/My Games/DoomRE</c>.</summary>
    public const string GameName = "DoomRE";

    /// <summary>Environment variable prefix for DoomRE configuration.</summary>
    public const string EnvPrefix = "DOOMRE";

    /// <summary>CLI description shown in <c>--help</c>.</summary>
    public const string Description = "Vanilla DOOM v1.9 open-source reimplementation.";

    /// <summary>Registers all DoomRE configuration records on <paramref name="builder"/>.</summary>
    public static void Configure(ConfigBuilder builder) =>
        builder
            .Add<RootGameDataConfig>()
            .Add<AppLaunchConfig>()
            .Add<AppRulesConfig>()
            .Add<AppNetConfig>();

    /// <summary>Creates a standalone <see cref="ConfigBuilder"/> for headless harnesses.</summary>
    public static ConfigBuilder CreateBuilder()
    {
        var builder = new ConfigBuilder()
            .WithDescription(Description)
            .WithEnvPrefix(EnvPrefix)
            .Add<RootLaunchConfig>();
        Configure(builder);
        return builder;
    }
}

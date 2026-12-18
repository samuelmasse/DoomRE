namespace DoomRE;

/// <summary>Offline miniaudio wrapper that forces <c>NoDevice = 1</c> for headless PCM verification.</summary>
public unsafe class OfflineMa(Ma inner) : MaWrapper(inner)
{
    /// <inheritdoc />
    public override MaResult EngineInit(MaEngineConfig* pConfig, MaEngine* pEngine)
    {
        var cfg = pConfig == null ? Inner.EngineConfigInit() : *pConfig;
        cfg.PContext = null;
        cfg.PDevice = null;
        cfg.NoDevice = 1;
        return Inner.EngineInit(&cfg, pEngine);
    }
}

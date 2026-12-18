namespace DoomRE;

/// <summary>Tears down pure world session state.</summary>
[WorldLoader]
public class WorldUnloader(Log log)
{
    /// <summary>Logs session teardown.</summary>
    public void Run() => log.Info("World scope unloaded.");
}

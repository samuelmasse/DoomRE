namespace DoomRE;

/// <summary>Initializes pure world session state.</summary>
[WorldLoader]
public class WorldLoader(Log log, WorldSession session)
{
    /// <summary>Logs session startup metadata.</summary>
    public void Run() =>
        log.Info($"World scope loaded (Skill={session.State.Rules.Skill}, Episode={session.State.Episode}, Map={session.State.Map}).");
}

namespace DoomRE;

/// <summary>Disposes <see cref="LevelEntArena"/> and its Indexed ECS context cleanly.</summary>
[LevelLoader]
public class LevelUnloader(LevelEntArena arena)
{
    /// <summary>Releases all level ECS allocations.</summary>
    public void Run() => arena.Dispose();
}

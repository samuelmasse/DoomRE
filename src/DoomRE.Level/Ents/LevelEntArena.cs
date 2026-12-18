namespace DoomRE;

/// <summary>Indexed ECS arena owning all live map object and sector thinker Ents in <see cref="LevelScope"/>.</summary>
[Level]
public class LevelEntArena(LevelEntIdxContext context) : EntIdxArena(context)
{
    /// <summary>Releases every allocated Ent and disposes the associated indexed context.</summary>
    public override void Dispose()
    {
        base.Dispose();
        context.Dispose();
    }
}

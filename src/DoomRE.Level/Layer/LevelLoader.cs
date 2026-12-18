namespace DoomRE;

/// <summary>Registers Indexed ECS bags, builds <see cref="LevelMap"/>, and spawns initial THINGS.</summary>
[LevelLoader]
public class LevelLoader(
    Log log,
    LevelDescriptor descriptor,
    LevelEntIdxContext context,
    LevelMobjBag mobjs,
    LevelSectorThinkerBag sectorThinkers,
    LevelMap map,
    LevelThingLinks links,
    LevelMobjSpawner spawner,
    LevelSimulation simulation)
{
    /// <summary>Loads pure level geometry, spawns initial map objects, and initializes simulation state.</summary>
    public void Run()
    {
        context.AddBag(mobjs);
        context.AddBag(sectorThinkers);
        map.Load();
        links.Initialize();
        spawner.SpawnAllMapThings();
        simulation.Initialize();
        log.Info($"Loaded map {descriptor.MapLumpName}: {map.Sectors.Length} sectors, {map.Linedefs.Length} lines, " +
            $"{mobjs.Ents.Length} mobjs.");
    }
}

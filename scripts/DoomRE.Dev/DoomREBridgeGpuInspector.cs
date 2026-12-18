namespace DoomRE;

/// <summary>Inspects DoomRE's Vulkan 1.3 resource layers (<see cref="AppVk"/>, <see cref="WorldVk"/>, <see cref="LevelVk"/>).</summary>
public class DoomREBridgeGpuInspector(DoomREBridgeLookup lookup) : IBridgeGpuInspector
{
    /// <inheritdoc />
    public bool HasGpu(InjectorScope scope)
    {
        foreach (var entry in scope.SnapshotInstances())
        {
            if (entry.Instance is VkLayer)
                return true;
        }

        return false;
    }

    /// <inheritdoc />
    public void CollectLayers(InjectorScope scope, List<BridgeGpuLayerInfo> layers)
    {
        var instances = scope.SnapshotInstances();
        var seen = new HashSet<VkLayer>(ReferenceEqualityComparer.Instance);

        for (var i = 0; i < instances.Length; i++)
        {
            if (instances[i].Instance is not VkLayer layer || !seen.Add(layer))
                continue;

            var name = layer.GetType().Name;
            var parent = ResolveParentName(layer);

            if (layer is AppVk)
            {
                var presenter = lookup.FindService<AppVulkanPresenter>(instances);
                var loaded = presenter != null && presenter.IsLoaded;
                var textures = loaded ? 2 : 0;
                var buffers = loaded ? 1 + VulkanGraphicsSession.FramesInFlight : 0;
                var samplers = loaded ? 1 : 0;
                var shaders = loaded ? 2 : 0;
                var pipelines = loaded ? 1 : 0;
                var total = textures + buffers + samplers + shaders + pipelines;
                layers.Add(new(name, parent, textures, buffers, 0, 0, 0, samplers, shaders, 0, 0, pipelines, 0, 0, total));
            }
            else layers.Add(new(name, parent, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
        }
    }

    private string? ResolveParentName(VkLayer layer) => layer switch
    {
        AppVk => nameof(RootVk),
        WorldVk => nameof(AppVk),
        LevelVk => nameof(WorldVk),
        _ => null,
    };
}

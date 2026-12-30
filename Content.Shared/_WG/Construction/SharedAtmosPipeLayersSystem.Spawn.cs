using Content.Shared.Atmos.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.Atmos.EntitySystems;

public abstract partial class SharedAtmosPipeLayersSystem
{
    /// <summary>
    /// The prototype that builds a pipe on a layer, where it has one of its own; otherwise the prototype itself.
    /// </summary>
    public string WgLayerPrototype(string prototype, AtmosPipeLayer layer)
    {
        return layer != AtmosPipeLayer.Primary
               && _protoManager.TryIndex<EntityPrototype>(prototype, out var proto)
               && proto.TryComp<AtmosPipeLayersComponent>(out var layers, Factory)
               && TryGetAlternativePrototype(layers, layer, out var alternative)
            ? alternative.Id
            : prototype;
    }

    /// <summary>
    /// Spawns a pipe on a layer. The layer is set before the pipe anchors, so it isn't refused for a pipe on the primary
    /// layer of the tile.
    /// </summary>
    public EntityUid WgSpawnOnLayer(string prototype, EntityCoordinates coordinates, AtmosPipeLayer layer)
    {
        var uid = EntityManager.CreateEntityUninitialized(WgLayerPrototype(prototype, layer), coordinates);
        if (TryComp<AtmosPipeLayersComponent>(uid, out var layers) && !layers.PipeLayersLocked)
            layers.CurrentPipeLayer = (AtmosPipeLayer) Math.Min((int) layer, layers.NumberOfPipeLayers - 1);

        EntityManager.InitializeAndStartEntity(uid);
        return uid;
    }
}

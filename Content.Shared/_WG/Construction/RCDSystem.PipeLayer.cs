using Content.Shared._WG.Construction;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.RCD.Components;
using Robust.Shared.Map;

namespace Content.Shared.RCD.Systems;

public partial class RCDSystem
{
    [Dependency] private SharedAtmosPipeLayersSystem _wgPipeLayers = default!;

    /// <summary>The prototype the device places now, for its ghost: its selected one, on its pipe layer.</summary>
    public string? WgPlacedPrototype(EntityUid uid, RCDComponent component)
    {
        var prototype = component.CachedPrototype.Prototype;
        return prototype != null
               && component.CachedPrototype.Mode == RcdMode.ConstructObject
               && TryComp<WGPipeLayerSwitchComponent>(uid, out var device)
            ? _wgPipeLayers.WgLayerPrototype(prototype, device.Layer)
            : prototype;
    }

    /// <summary>Spawns what the device builds, on its pipe layer if it has a layer switch.</summary>
    private EntityUid WgSpawnObject(EntityUid uid, string prototype, EntityCoordinates coordinates)
    {
        return TryComp<WGPipeLayerSwitchComponent>(uid, out var device)
            ? _wgPipeLayers.WgSpawnOnLayer(prototype, coordinates, device.Layer)
            : SpawnAttachedTo(prototype, coordinates);
    }
}

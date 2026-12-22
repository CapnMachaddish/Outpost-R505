using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;

namespace Content.Shared._Mono.ShipRepair;

public abstract partial class SharedShipRepairSystem
{
    [Dependency] private SharedAtmosPipeLayersSystem _wgPipeLayers = default!;

    /// <summary>Puts a rebuilt pipe, vent or scrubber back on the pipe layer it was recorded on.</summary>
    public void WgRestorePipeLayer(EntityUid rebuilt, ShipRepairEntitySpecifier spec)
    {
        if (spec.WgPipeLayer is { } layer && TryComp<AtmosPipeLayersComponent>(rebuilt, out var layers) && layers.CurrentPipeLayer != layer)
            _wgPipeLayers.SetPipeLayer((rebuilt, layers), layer);
    }
}

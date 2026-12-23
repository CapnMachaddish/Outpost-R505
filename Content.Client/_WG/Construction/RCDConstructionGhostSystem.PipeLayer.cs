using Content.Shared._WG.Construction;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;

namespace Content.Client.RCD;

public sealed partial class RCDConstructionGhostSystem
{
    [Dependency] private SharedAtmosPipeLayersSystem _wgPipeLayers = default!;

    /// <summary>
    /// Shows the ghost on the device's pipe layer. Parts with a prototype per layer are on it already; a vent or a filter
    /// has one prototype for all of them.
    /// </summary>
    private void WgShowPipeLayer(EntityUid device)
    {
        if (!TryComp<WGPipeLayerSwitchComponent>(device, out var layerSwitch)
            || _placementManager.CurrentPlacementOverlayEntity is not { } ghost
            || !TryComp<AtmosPipeLayersComponent>(ghost, out var layers))
            return;

        var layer = (AtmosPipeLayer) Math.Min((int) layerSwitch.Layer, layers.NumberOfPipeLayers - 1);
        if (layers.CurrentPipeLayer != layer)
            _wgPipeLayers.SetPipeLayer((ghost, layers), layer);
    }
}

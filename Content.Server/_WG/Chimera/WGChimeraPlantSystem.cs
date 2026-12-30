using Content.Server._WG.Planets;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Chimera;

/// <summary>Tells a chimera why it can't plant biomass or a flesh wall on a tile, instead of nothing happening.</summary>
public sealed partial class WGChimeraPlantSystem : EntitySystem
{
    [Dependency] private AnchorableSystem _anchorable = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlanetBiomassSystem _biomass = default!;

    /// <summary>True, with a popup at the tile for the performer, when the entity can't be placed there.</summary>
    public bool Refuses(EntityUid performer, EntityCoordinates target, EntProtoId? entity, int layer, int mask)
    {
        if (Reason(target, entity, layer, mask) is not { } reason)
            return false;

        _popup.PopupCoordinates(Loc.GetString(reason), target, performer);
        return true;
    }

    /// <summary>The message for why the entity can't be placed there, or null when it can.</summary>
    public LocId? Reason(EntityCoordinates target, EntProtoId? entity, int layer, int mask)
    {
        if (entity is not { } id)
            return null;

        if (_transform.GetGrid(target) is not { } grid || !TryComp<MapGridComponent>(grid, out var mapGrid))
            return "wg-chimera-plant-no-floor";

        var restricted = _proto.Index(id).TryComp<WGPlanetBiomassRestrictionComponent>(out _, EntityManager.ComponentFactory);
        if (restricted && _biomass.IsTerrain(target))
            return "wg-chimera-plant-terrain";

        if (!_anchorable.TileFree((grid, mapGrid), _map.TileIndicesFor(grid, mapGrid, target), layer, mask))
            return "wg-chimera-plant-blocked";

        return restricted && _biomass.IsFull(target) ? "wg-chimera-plant-full" : null;
    }
}

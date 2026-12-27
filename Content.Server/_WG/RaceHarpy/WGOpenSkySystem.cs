using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.WolfWeather;
using Content.Server.Light.EntitySystems;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Planets;
using Content.Shared.Light.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.RaceHarpy;

/// <summary>Whether something has a planet's open sky over it, or elsewhere an open level.</summary>
public sealed partial class WGOpenSkySystem : EntitySystem
{
    [Dependency] private CEZLevelsSystem _zLevels = default!;
    [Dependency] private RoofSystem _roofs = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    /// <summary>Whether there is nothing over it: no roof, no floor of the level above, no vessel and no cavern.</summary>
    public bool IsOpen(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } map || _containers.IsEntityOrParentInContainer(uid))
            return false;

        var levels = TryComp<CEZMapComponent>(map, out var level);
        if (levels && _zLevels.HasTileAbove(uid))
            return false;

        // Off a planet only an open level overhead counts. A floor of grass or sand in a ship is still indoors.
        var planet = HasComp<WGPlanetLayerComponent>(map);
        if (planet ? level is { Depth: < 0 } : !levels || !_zLevels.TryMapUp((map, level), out _))
            return false;

        // In open air, with no ground or vessel around it.
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return true;

        TryComp<RoofComponent>(gridUid, out var roof);
        var tile = _maps.GetTileRef(gridUid, grid, xform.Coordinates);
        return planet
            ? _weather.IsExposed((gridUid, grid, roof), tile)
            : roof == null || !_roofs.IsRooved((gridUid, grid, roof), tile.GridIndices);
    }
}
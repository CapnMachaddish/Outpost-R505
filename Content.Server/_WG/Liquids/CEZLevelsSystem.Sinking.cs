using Content.Server._WG.Liquids;
using Content.Shared._CE.ZLevels.Core.Components;

namespace Content.Server._CE.ZLevels.Core;

public sealed partial class CEZLevelsSystem
{
    /// <summary>Reject docked and multi-level hulls before streaming any seabed chunks.</summary>
    internal bool WgCanSinkHull(EntityUid hull)
    {
        if (TryGetGridNetwork(hull, out var network) && network.Comp.Grids.Count > 1)
            return false;

        foreach (var dock in _dockSystem.GetDocks(hull))
        {
            if (TryComp<Content.Server.Shuttles.Components.DockingComponent>(dock, out var port) && port.Docked)
                return false;
        }
        return true;
    }

    /// <summary>Transfer riders and cargo to the linked seabed after checking the landing.</summary>
    internal bool WgSinkHull(EntityUid hull, EntityUid target)
    {
        if (!TryComp<WGOceanLayerComponent>(Transform(hull).MapUid, out var surface) || surface.Submerged ||
            surface.Other != target || !TryComp<CEZMapComponent>(target, out var bed))
            return false;

        var group = new HashSet<EntityUid> { hull };
        MoveGridSetToMap(group, target, -1, bed.Depth);
        return Transform(hull).MapUid == target;
    }

    /// <summary>Raise a dry hull and its riders to the sea over it, after checking the water there.</summary>
    internal bool WgRefloatHull(EntityUid hull, EntityUid target)
    {
        if (!TryComp<WGOceanLayerComponent>(Transform(hull).MapUid, out var bed) || !bed.Submerged ||
            bed.Other != target || !TryComp<CEZMapComponent>(target, out var surface))
            return false;

        var group = new HashSet<EntityUid> { hull };
        MoveGridSetToMap(group, target, 1, surface.Depth);
        return Transform(hull).MapUid == target;
    }
}

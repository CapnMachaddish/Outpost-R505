using Content.Server._WG.AsteroidMining;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Power.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Power.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.ColdStorage;

/// <summary>Which grids may enter stasis, and whether a player ship is working.</summary>
public sealed partial class WGGridStasisSystem
{
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private readonly HashSet<Entity<ApcComponent>> _apcs = new();
    private readonly HashSet<Entity<PowerSupplierComponent>> _suppliers = new();

    /// <summary>Grids holding up the Lattice, which reads every anchor and relay in the sector wherever players are.</summary>
    private readonly HashSet<EntityUid> _anchored = new();

    /// <summary>Starts watching new grids and refreshes what decides each one's policy, which rarely changes.</summary>
    private void RefreshRegistry()
    {
        _anchored.Clear();
        var anchors = AllEntityQuery<WGLatticeAnchorComponent, TransformComponent>();
        while (anchors.MoveNext(out _, out _, out var anchorXform))
        {
            if (anchorXform.GridUid is { } held)
                _anchored.Add(held);
        }

        var query = AllEntityQuery<MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!_grids.TryGetValue(uid, out var rec))
                _grids[uid] = rec = new WGStasisGrid { Grid = uid };

            rec.Policy = PolicyOf(uid, xform);
        }
    }

    /// <summary>What may happen to a grid by where it is and who owns it.</summary>
    public WGStasisPolicy PolicyOf(EntityUid grid, TransformComponent xform)
    {
        // Planets and anything standing on one are Dormancy's; a jump, a vehicle's cabin and a rock are never worth it,
        // and an anchor asleep would count as lost.
        if (xform.MapUid is not { } map
            || map == grid
            || xform.ParentUid != map
            || _dormancy.PlanetOf(map) != null
            || HasComp<FTLMapComponent>(map)
            || HasComp<VehicleInteriorLinkComponent>(map)
            || HasComp<VehicleInteriorComponent>(grid)
            || HasComp<WGAsteroidGridComponent>(grid)
            || HasComp<WGLatticeAnchorStationComponent>(grid)
            || _anchored.Contains(grid))
            return WGStasisPolicy.Never;

        // A hull claimed from its crew is its owner's, whatever it still carries from them.
        if (HasComp<ShuttleDeedComponent>(grid))
            return WGStasisPolicy.PlayerShip;

        if (HasComp<WGEncounterGridComponent>(grid) || HasComp<WGCrewShipProfileComponent>(grid))
            return WGStasisPolicy.NpcShip;

        return IsStation(grid) ? WGStasisPolicy.Station : WGStasisPolicy.Ownerless;
    }

    /// <summary>A station's grid or a point of interest's; a bought ship may be its own station for late joins, but its deed makes it a ship.</summary>
    private bool IsStation(EntityUid grid)
    {
        return (HasComp<StationMemberComponent>(grid) || HasComp<WGTradeStationComponent>(grid)) && !HasComp<ShuttleDeedComponent>(grid);
    }

    /// <summary>Whether a player ship about to enter stasis is running, which keeps it awake: a supplier putting out power, or an APC with its breaker on and charge left.</summary>
    private bool IsWorking(EntityUid grid)
    {
        if (!_gridQuery.TryComp(grid, out var gridComp))
            return false;

        _suppliers.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, gridComp.LocalAABB, _suppliers);
        foreach (var supplier in _suppliers)
        {
            if (supplier.Comp.Enabled && supplier.Comp.CurrentSupply > 0f)
                return true;
        }

        _apcs.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, gridComp.LocalAABB, _apcs);
        foreach (var apc in _apcs)
        {
            if (apc.Comp.MainBreakerEnabled
                && TryComp<BatteryComponent>(apc, out var battery)
                && battery.CurrentCharge > 0f)
                return true;
        }

        return false;
    }
}

using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Planets;
using Content.Server._WG.Waypoints;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Waypoints;
using Robust.Shared.Map;

namespace Content.Server._WG.Contracts;

/// <summary>Claim labels and crew waypoints.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGWaypointSystem _waypoints = default!;

    /// <summary>Labels a bounty's ships or a wreck with who holds the contract, as they appear.</summary>
    private void Claim(WGContract contract)
    {
        var claimant = Claimant(contract);
        if (contract.WreckGrid is { } wreck && contract.Claimed.Add(wreck) && !TerminatingOrDeleted(wreck))
            _meta.SetEntityName(wreck, Loc.GetString("wg-contract-claimed-name", ("name", Name(wreck)), ("claimant", claimant)));

        foreach (var twin in contract.ExtraWrecks)
        {
            if (contract.Claimed.Add(twin) && !TerminatingOrDeleted(twin))
                _meta.SetEntityName(twin, Loc.GetString("wg-contract-claimed-name", ("name", Name(twin)), ("claimant", claimant)));
        }

        if (Objective(contract) is not WGContractBounty
            || contract.EncounterEntity is not { } encounter || !TryComp<WGEncounterComponent>(encounter, out var comp))
            return;

        foreach (var ship in comp.Ships.Values)
        {
            if (ship.Virtual || TerminatingOrDeleted(ship.Grid) || !contract.Claimed.Add(ship.Grid))
                continue;

            _meta.SetEntityName(ship.Grid, Loc.GetString("wg-contract-claimed-name", ("name", Name(ship.Grid)), ("claimant", claimant)));
        }
    }

    /// <summary>The holder's crew name, else the holder.</summary>
    private string Claimant(WGContract contract)
    {
        return contract.User is { } user && _crews.CrewNameOf(user) is { } crew ? crew : ShownName(contract.Character);
    }

    /// <summary>Where a live contract's target is now: a ship, a wreck or cargo waiting for pickup.</summary>
    private MapCoordinates? MarkerPosition(WGContract contract)
    {
        // While its target is still being searched for, the waypoint is the middle of the search circle.
        return ClueSpot(contract) ?? TrueSpot(contract);
    }

    /// <summary>Where the work really is: its target, wreck, cargo or next point.</summary>
    private MapCoordinates? TrueSpot(WGContract contract)
    {
        if (PlanetDevice(contract) is { } device)
            return _transform.GetMapCoordinates(device);

        switch (Objective(contract))
        {
            case WGContractResponse:
                return ResponseLocation(contract);
            case WGContractBounty:
            case WGContractEscort:
                return TargetPosition(contract) is { } target && contract.Site is { } site ? new MapCoordinates(target, site.MapId) : contract.Site;
            case WGContractRecovery:
            case WGContractSurvey:
            case WGContractTow:
                return contract.WreckGrid is { } wreck && !TerminatingOrDeleted(wreck) ? _transform.GetMapCoordinates(wreck) : contract.Site;
            case WGContractCourier when (contract.Origin ?? contract.Pickup) is { } pickup:
                return contract.Items.FirstOrDefault(i => !TerminatingOrDeleted(i) && OnStation(i, pickup)) is { Valid: true } waiting
                    ? _transform.GetMapCoordinates(waiting)
                    : null;
            case WGContractSupply:
            case WGContractMailRun:
                return WaitingCargo(contract) is { } left ? _transform.GetMapCoordinates(left) : null;
            case WGContractSweep:
            case WGContractDeploy:
                return NextPoint(contract);
            case WGContractPicket:
            case WGContractConstruct:
                return contract.Site;
            case WGContractHunt:
                return contract.Quarry is { } quarry && !TerminatingOrDeleted(quarry) ? _transform.GetMapCoordinates(quarry) : contract.Site;
            case WGContractClear:
            case WGContractRepair:
            case WGContractDownload:
            case WGContractInspect:
            case WGContractOperation:
                return contract.WreckGrid is { } derelict && !TerminatingOrDeleted(derelict)
                    ? _transform.GetMapCoordinates(derelict)
                    : contract.Site;
        }

        return null;
    }

    /// <summary>A live contract's cargo that lies loose on the station it was left at; null once it is all picked up.</summary>
    private EntityUid? WaitingCargo(WGContract contract)
    {
        if (contract.Status != WGContractStatus.Active || (contract.Origin ?? contract.Pickup) is not { } pickup)
            return null;

        foreach (var item in contract.Items)
        {
            if (!TerminatingOrDeleted(item) && OnStation(item, pickup) && Transform(item) is { GridUid: { } grid, ParentUid: var parent }
                && parent == grid)
                return item;
        }

        return null;
    }

    /// <summary>Where a contract's waiting cargo is: which way and how far from a viewer on the same map, and its coordinates.</summary>
    private string? CargoSpot(WGContract contract, EntityUid? viewer)
    {
        if (WaitingCargo(contract) is not { } cargo || (contract.Origin ?? contract.Pickup) is not { } station)
            return null;

        var at = _transform.GetMapCoordinates(cargo);
        // As text, so the coordinates read as the helm shows them.
        var (x, y) = (at.X.ToString("0"), at.Y.ToString("0"));
        return viewer is { } body && BearingFrom(body, at) is { } bearing
            ? Loc.GetString("wg-contract-cargo-spot-bearing", ("station", StationName(station)), ("bearing", bearing), ("x", x), ("y", y))
            : Loc.GetString("wg-contract-cargo-spot", ("station", StationName(station)), ("x", x), ("y", y));
    }

    /// <summary>A planetside repair, download or inspection's device while it exists.</summary>
    private EntityUid? PlanetDevice(WGContract contract)
    {
        if (contract.PlanetSite == null
            || Objective(contract) is not (WGContractRepair or WGContractDownload or WGContractInspect)
            || contract.Targets.FirstOrDefault() is not { Valid: true } device || TerminatingOrDeleted(device))
            return null;

        return device;
    }

    /// <summary>Puts or moves each live contract's waypoint on its crew's ships; deleted ones stay deleted.</summary>
    private void UpdateMarkers()
    {
        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGContractStatus.Active || contract.User is not { } user)
                continue;

            // Private work is tracked on the signers' PDAs, never on a shared radar.
            if (contract.Signatures != null)
                continue;

            Claim(contract);
            if (MarkerPosition(contract) is not { } at)
            {
                // Its cargo is under way, so nothing waits at the pickup any more.
                if (Objective(contract) is WGContractCourier or WGContractSupply or WGContractMailRun)
                    ClearMarkers(contract);
                continue;
            }

            var name = MarkerName(contract.Id, Depth(contract));
            var bodies = _crews.CrewInRound(user).Select(member => member.Body).ToList();
            if (MobOf(new WGContractHolder(user, contract.Character)) is { } holder)
                bodies.Add(holder);

            foreach (var body in bodies)
            {
                if (Transform(body).GridUid is not { } ship || !HasComp<ShuttleDeedComponent>(ship))
                    continue;

                var known = contract.Markers.TryGetValue(ship, out var id);
                if (known && id == null)
                    continue;

                var placed = _waypoints.Place(ship, id, name, MarkerOnMap(ship, at));
                if (placed != null || known)
                    contract.Markers[ship] = placed;
            }
        }
    }

    /// <summary>
    /// Where a ship's waypoint for a target on a world's layer goes: the same spot on whichever layer of that world the
    /// ship is on, since the layers line up; the world's sector body while the ship is on the sector map; else the target.
    /// </summary>
    private MapCoordinates MarkerOnMap(EntityUid ship, MapCoordinates at)
    {
        var xform = Transform(ship);
        if (xform.MapUid is not { } map || !_map.TryGetMap(at.MapId, out var target) || map == target.Value
            || CompOrNull<WGPlanetLayerComponent>(target.Value)?.Network is not { } network)
            return at;

        if (CompOrNull<WGPlanetLayerComponent>(map)?.Network == network)
            return new MapCoordinates(at.Position, xform.MapID);

        if (TryGetEntity(network, out var networkUid) && CompOrNull<WGPlanetNetworkComponent>(networkUid)?.Planet is { } body
            && !TerminatingOrDeleted(body) && Transform(body).MapUid == map)
            return _transform.GetMapCoordinates(body);

        return at;
    }

    /// <summary>The crew ships with a waypoint for the live contract holding a site on a ground, in order; empty for none.</summary>
    public List<EntityUid> SiteShips(EntityUid ground, int site)
    {
        var ships = new List<EntityUid>();
        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGContractStatus.Active || contract.PlanetGround != ground || contract.PlanetSite != site)
                continue;

            foreach (var (ship, id) in contract.Markers)
            {
                // The ship's crew may have deleted the waypoint since.
                if (id is { } waypoint && !TerminatingOrDeleted(ship) && TryComp<WGWaypointsComponent>(ship, out var waypoints)
                    && waypoints.Waypoints.Any(w => w.Id == waypoint))
                    ships.Add(ship);
            }
        }

        ships.Sort();
        return ships;
    }

    private const string DepthSurface = "surface";
    private const string DepthCavern = "cavern";

    /// <summary>Whether a planetside contract's site is on the surface or in the cavern below it; null for work with no such site.</summary>
    private string? Depth(WGContract contract)
    {
        var objective = Objective(contract);
        // A supply has no site: its goods are gathered anywhere on the world.
        if (objective is WGContractSupply || objective.Planet is not { } planet)
            return null;

        return planet.Cavern ? DepthCavern : DepthSurface;
    }

    private string MarkerName(int id, string? depth) => Loc.GetString("wg-contract-marker-name", ("id", id), ("depth", depth ?? "none"));

    /// <summary>A company's side: its contract faction, else itself; null for none.</summary>
    private string? SideOf(string? company)
    {
        if (string.IsNullOrEmpty(company) || company == "None")
            return null;

        foreach (var faction in _proto.EnumeratePrototypes<WGContractFactionPrototype>())
        {
            if (faction.Companies.Any(c => c.Id == company))
                return faction.ID;
        }

        return company;
    }

    /// <summary>Removes a contract's waypoints, from split-off pieces of its ships too.</summary>
    private void ClearMarkers(WGContract contract)
    {
        if (contract.Markers.Count == 0)
            return;

        // Under any depth, as an earlier stage's waypoint may still carry its own.
        var names = new[] { null, DepthSurface, DepthCavern }
            .Select(depth => WGWaypointRules.CleanName(MarkerName(contract.Id, depth))).ToList();
        var query = EntityQueryEnumerator<WGWaypointsComponent>();
        while (query.MoveNext(out var grid, out var waypoints))
        {
            foreach (var waypoint in waypoints.Waypoints.Where(w => names.Contains(w.Name)).ToList())
            {
                _waypoints.Remove(grid, waypoint.Id);
            }
        }

        contract.Markers.Clear();
    }
}

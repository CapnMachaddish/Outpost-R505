using System.Linq;
using System.Numerics;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared._WG.Contracts;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>First-steps objectives: errands between pads, pests aboard, a first flight and a first landing.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Compass points from north, clockwise, for naming where a pad stands.</summary>
    private static readonly string[] Directions =
    [
        "wg-contract-direction-n", "wg-contract-direction-ne", "wg-contract-direction-e", "wg-contract-direction-se",
        "wg-contract-direction-s", "wg-contract-direction-sw", "wg-contract-direction-w", "wg-contract-direction-nw",
    ];

    private void InitializeErrands()
    {
        SubscribeLocalEvent<WGContractDropComponent, ExaminedEvent>(OnPadExamined);
    }

    /// <summary>A pad names itself, and tells someone carrying an errand's cargo for it that this is the place.</summary>
    private void OnPadExamined(Entity<WGContractDropComponent> ent, ref ExaminedEvent args)
    {
        if (_station.GetOwningStation(ent) is not { } station)
            return;

        using (args.PushGroup(nameof(WGContractDropComponent)))
        {
            args.PushMarkup(Loc.GetString("wg-contract-pad-examine", ("place", PadPlace(ent, station)), ("station", StationName(station))));
            if (HolderOf(args.Examiner) is not { } holder)
                return;

            foreach (var contract in ActiveForCrew(holder.User))
            {
                if (contract.Pad != ent.Owner || Objective(contract) is not WGContractErrand)
                    continue;

                args.PushMarkup(Loc.GetString("wg-contract-pad-examine-yours", ("title", Title(contract))));
                break;
            }
        }
    }

    /// <summary>Rolls an errand, first flight or first landing; null if the objective is none of them.</summary>
    private bool? TryRollErrand(WGContract contract, WGContractPrototype template, EntityUid board)
    {
        switch (Objective(contract))
        {
            case WGContractErrand errand:
                // Run aboard the contractor's own station; the far pad is picked on signing.
                if (Pads(contract.Home).Count < 2)
                    return false;

                contract.Destination = contract.Home;
                contract.Count = _random.Next(errand.Count.X, Math.Max(errand.Count.X, errand.Count.Y) + 1);
                contract.Reward += errand.PerPackage * contract.Count;
                return true;
            case WGContractPests pests:
                contract.Destination = contract.Home;
                contract.Count = _random.Next(pests.Count.X, Math.Max(pests.Count.X, pests.Count.Y) + 1);
                contract.Reward += pests.PerPest * contract.Count;
                return true;
            case WGContractLaunch:
            case WGContractLanding:
                contract.Destination = board;
                return true;
        }

        return null;
    }

    /// <summary>Hands out an errand's packages for a pad far enough from the board; null if the objective is none of these.</summary>
    private bool? TryStartErrand(WGContract contract, WGContractObjective objective, EntityUid board)
    {
        switch (objective)
        {
            case WGContractErrand errand:
            {
                var from = _transform.GetMapCoordinates(board);
                if (_station.GetOwningStation(board) is not { } station || BoardDrop(board) is not { } coords)
                    return false;

                var pads = Pads(station).Where(p =>
                {
                    var at = _transform.GetMapCoordinates(p);
                    return at.MapId == from.MapId && (at.Position - from.Position).Length() >= errand.MinDistance;
                }).ToList();
                if (pads.Count == 0)
                    return false;

                var pad = _random.Pick(pads);
                contract.Pad = pad;
                contract.Destination = station;
                NamePads(station);
                var place = PadPlace(pad, station);
                for (var i = 0; i < contract.Count; i++)
                {
                    var package = SpawnAtPosition(errand.Package, coords);
                    Track(contract, package);
                    _meta.SetEntityName(package, Loc.GetString("wg-contract-errand-package-name", ("name", Name(package)), ("place", place)));
                }

                return true;
            }
            case WGContractPests pests:
                return LoosePests(contract, pests, board);
            case WGContractLaunch:
            case WGContractLanding:
                return true;
        }

        return null;
    }

    /// <summary>Checks an errand, first flight or first landing; false if the objective is none of them.</summary>
    private bool CheckErrand(WGContract contract, WGContractObjective objective)
    {
        switch (objective)
        {
            case WGContractErrand errand:
            {
                if (contract.Pad is not { } pad || TerminatingOrDeleted(pad))
                {
                    Void(contract, "wg-contract-reason-pad-gone");
                    return true;
                }

                var at = _transform.GetMapCoordinates(pad);
                foreach (var item in contract.Items)
                {
                    if (TerminatingOrDeleted(item) || !TryComp<WGContractItemComponent>(item, out var comp) || comp.Delivered)
                        continue;

                    var spot = _transform.GetMapCoordinates(item);
                    if (spot.MapId != at.MapId || (spot.Position - at.Position).Length() > errand.Range)
                        continue;

                    // Set down, not carried: a package in a hand or a bag is still on its way, so its carrier is told once.
                    if (_containers.IsEntityOrParentInContainer(item))
                    {
                        if (!comp.PadHinted && _containers.TryGetOuterContainer(item, Transform(item), out var outer))
                        {
                            comp.PadHinted = true;
                            _popup.PopupEntity(Loc.GetString("wg-contract-pad-set-down"), outer.Owner, outer.Owner, PopupType.Medium);
                        }

                        continue;
                    }

                    comp.Delivered = true;
                    contract.Delivered++;
                    QueueDel(item);
                    _dirty = true;
                    if (contract.Delivered < contract.Count && contract.User is { } user)
                        Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-package-delivered",
                            ("title", Title(contract)), ("done", contract.Delivered), ("count", contract.Count)));
                }

                if (contract.Delivered >= contract.Count)
                    Complete(contract);
                return true;
            }
            case WGContractPests:
            {
                var left = PestsLeft(contract).Count;
                if (contract.Count - left != contract.Delivered)
                {
                    contract.Delivered = contract.Count - left;
                    _dirty = true;
                }

                if (left == 0)
                    Complete(contract);
                return true;
            }
            case WGContractLaunch launch:
                if (CrewBodies(contract).Any(body => Launched(body, contract.Destination, launch.Distance)))
                    Complete(contract);
                return true;
            case WGContractLanding:
                if (CrewBodies(contract).Any(Landed))
                    Complete(contract);
                return true;
        }

        return false;
    }

    /// <summary>How the board and app show an errand, first flight or first landing; false if the objective is none of them.</summary>
    private bool ViewErrand(WGContract contract, WGContractObjective objective, WGContractView view, bool active)
    {
        switch (objective)
        {
            case WGContractErrand:
            {
                view.Site = WGContractSite.Station;
                var place = contract.Pad is { } pad && !TerminatingOrDeleted(pad) && _station.GetOwningStation(pad) is { } station
                    ? PadPlace(pad, station)
                    : null;
                view.Location = Loc.GetString("wg-contract-location-errand", ("station", StationName(contract.Destination)),
                    ("place", place ?? string.Empty), ("known", place != null));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-errand",
                    ("done", contract.Delivered), ("count", contract.Count), ("place", place ?? string.Empty), ("known", place != null)),
                    contract.Delivered >= contract.Count));
                if (active && contract.Pad is { } target && !TerminatingOrDeleted(target))
                    view.Coordinates = _transform.GetWorldPosition(target);
                return true;
            }
            case WGContractPests:
            {
                view.Site = WGContractSite.Station;
                view.Location = Loc.GetString("wg-contract-location-pests", ("station", StationName(contract.Destination)));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-pests",
                    ("done", contract.Delivered), ("count", contract.Count), ("active", active)), active && contract.Delivered >= contract.Count));
                if (active && PestsLeft(contract).FirstOrDefault() is { Valid: true } pest)
                    view.Coordinates = _transform.GetWorldPosition(pest);
                return true;
            }
            case WGContractLaunch launch:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-launch", ("station", StationName(contract.Destination)),
                    ("metres", (int) launch.Distance));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-launch",
                    ("station", StationName(contract.Destination)), ("metres", (int) launch.Distance)), false));
                return true;
            case WGContractLanding:
                view.Site = WGContractSite.Planet;
                view.Location = Loc.GetString("wg-contract-location-landing");
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-landing"), false));
                return true;
        }

        return false;
    }

    /// <summary>Spawns a pest contract's vermin on reachable floor away from the board. False if there isn't room.</summary>
    private bool LoosePests(WGContract contract, WGContractPests pests, EntityUid board)
    {
        if (pests.Mobs.Count == 0 || _station.GetOwningStation(board) is not { } station || _station.GetLargestGrid(station) is not { } gridUid
            || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        // Only floor reachable from the board through public doors.
        var from = _transform.GetWorldPosition(board);
        if (BoardDrop(board) is not { } drop || Transform(drop.EntityId).GridUid != gridUid)
            return false;

        var floor = ReachableFloor(gridUid, grid, _map.TileIndicesFor(gridUid, grid, drop))
            .Where(tile => (_transform.ToMapCoordinates(_map.GridTileToLocal(gridUid, grid, tile)).Position - from).Length() >= pests.MinDistance)
            .ToList();
        var placed = 0;
        for (var attempt = 0; attempt < 400 && placed < contract.Count && floor.Count > 0; attempt++)
        {
            var at = _map.GridTileToLocal(gridUid, grid, _random.Pick(floor));

            var pest = SpawnAttachedTo(_random.Pick(pests.Mobs), at);
            // Not ghost roles: a player in one could keep it out of reach for good, and it is deleted when the job ends.
            RemComp<GhostTakeoverAvailableComponent>(pest);
            RemComp<GhostRoleComponent>(pest);
            contract.Spawned.Add(pest);
            placed++;
        }

        if (placed < contract.Count)
            return false;

        contract.Destination = station;
        return true;
    }

    /// <summary>How many tiles a walk from the board covers looking for floor to let pests loose on.</summary>
    private const int PestFloorTiles = 6000;

    /// <summary>Floor reachable from a tile through open floor and public doors.</summary>
    private List<Vector2i> ReachableFloor(EntityUid gridUid, MapGridComponent grid, Vector2i start)
    {
        var floor = new List<Vector2i>();
        var seen = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);
        while (queue.Count > 0 && seen.Count <= PestFloorTiles)
        {
            var tile = queue.Dequeue();
            if (IsClearTile(gridUid, grid, tile) && Indoors(gridUid, grid, tile))
                floor.Add(tile);

            foreach (var step in new[] { new Vector2i(0, -1), new Vector2i(1, 0), new Vector2i(0, 1), new Vector2i(-1, 0) })
            {
                var next = tile + step;
                if (!seen.Add(next) || !_map.TryGetTileRef(gridUid, grid, next, out var nextTile) || _turf.IsSpace(nextTile))
                    continue;

                if (_turf.IsTileBlocked(gridUid, next, CollisionGroup.Impassable, grid) && !PublicDoor(gridUid, grid, next))
                    continue;

                queue.Enqueue(next);
            }
        }

        return floor;
    }

    /// <summary>Whether a tile is indoors: no side borders space.</summary>
    private bool Indoors(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var step in new[] { new Vector2i(0, -1), new Vector2i(1, 0), new Vector2i(0, 1), new Vector2i(-1, 0) })
        {
            if (!_map.TryGetTileRef(gridUid, grid, tile + step, out var side) || _turf.IsSpace(side))
                return false;
        }

        return true;
    }

    /// <summary>Whether a tile holds a door anyone may open.</summary>
    private bool PublicDoor(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(gridUid, grid, tile);
        var door = false;
        while (anchored.MoveNext(out var uid))
        {
            if (!HasComp<DoorComponent>(uid))
                continue;

            if (TryComp<AccessReaderComponent>(uid, out var reader) && reader.Enabled
                && (reader.AccessLists.Count > 0 || reader.AccessKeys.Count > 0))
                return false;

            door = true;
        }

        return door;
    }

    /// <summary>Takes back a pest contract's vermin still alive once it ends, or when only some could be let loose.</summary>
    private void ReleasePests(WGContract contract)
    {
        if (Objective(contract) is not WGContractPests)
            return;

        foreach (var pest in PestsLeft(contract))
        {
            // Never a body someone plays.
            if (!_mind.TryGetMind(pest, out _, out _))
                QueueDel(pest);
        }

        contract.Spawned.Clear();
    }

    /// <summary>A pest contract's vermin still alive.</summary>
    private List<EntityUid> PestsLeft(WGContract contract)
    {
        return contract.Spawned.Where(pest => !TerminatingOrDeleted(pest) && HasComp<Content.Shared.Mobs.Components.MobStateComponent>(pest)
                                              && !_mobState.IsDead(pest)).ToList();
    }

    /// <summary>The contract pads on a station's grids, asleep in stasis or not.</summary>
    private List<EntityUid> Pads(EntityUid station)
    {
        var pads = new List<EntityUid>();
        var query = AllEntityQuery<WGContractDropComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != null && _station.GetOwningStation(uid, xform) == station)
                pads.Add(uid);
        }

        return pads;
    }

    /// <summary>
    /// Where a pad stands, as a compass point from the middle of its grid on the grid's own axes, so it matches the map as
    /// drawn: "north-east". Pads sharing a point are told apart as inner and outer, or numbered from the middle out.
    /// </summary>
    private string PadPlace(EntityUid pad, EntityUid station)
    {
        if (PadOffset(pad) is not { } offset)
            return Loc.GetString("wg-contract-direction-unknown");

        var point = CompassIndex(offset, out var middle);
        var place = middle ? Loc.GetString("wg-contract-direction-middle") : Loc.GetString(Directions[point]);
        var grid = Transform(pad).GridUid;
        var twins = Pads(station)
            .Where(other => Transform(other).GridUid == grid && PadOffset(other) is { } o && CompassIndex(o, out var m) == point && m == middle)
            .OrderBy(other => PadOffset(other)!.Value.LengthSquared())
            .ThenBy(other => other.Id)
            .ToList();
        if (twins.Count < 2)
            return place;

        var rank = twins.IndexOf(pad);
        return twins.Count == 2
            ? Loc.GetString(rank == 0 ? "wg-contract-pad-inner" : "wg-contract-pad-outer", ("place", place))
            : Loc.GetString("wg-contract-pad-numbered", ("place", place), ("number", rank + 1));
    }

    /// <summary>A pad's offset from the middle of its grid, on the grid's own axes; null off a grid.</summary>
    private Vector2? PadOffset(EntityUid pad)
    {
        var xform = Transform(pad);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return null;

        return Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(grid)) - gridComp.LocalAABB.Center;
    }

    /// <summary>Which of the eight compass points an offset points to, north being +Y; within 5 m it is the middle.</summary>
    private static int CompassIndex(Vector2 offset, out bool middle)
    {
        middle = offset.LengthSquared() < 25f;
        var bearing = (Math.Atan2(offset.X, offset.Y) * 180 / Math.PI + 360) % 360;
        return (int) Math.Round(bearing / 45) % 8;
    }

    /// <summary>Names a station's pads by where they stand, so hovering over one says which it is.</summary>
    private void NamePads(EntityUid station)
    {
        foreach (var pad in Pads(station))
        {
            var name = Loc.GetString("wg-contract-pad-name", ("place", PadPlace(pad, station)));
            if (Name(pad) != name)
                _meta.SetEntityName(pad, name);
        }
    }

    /// <summary>
    /// Which way a point lies from a body, "about 30 m north-east", on the axes of the grid the body stands on; null on
    /// another map.
    /// </summary>
    private string? BearingFrom(EntityUid body, MapCoordinates target, bool fromBoard = false)
    {
        var xform = Transform(body);
        var at = _transform.GetMapCoordinates(xform);
        if (at.MapId != target.MapId)
            return null;

        var offset = target.Position - at.Position;
        if (xform.GridUid is { } grid)
        {
            var inverse = _transform.GetInvWorldMatrix(grid);
            offset = Vector2.Transform(target.Position, inverse) - Vector2.Transform(at.Position, inverse);
        }

        var metres = offset.Length();
        var from = fromBoard ? "board" : "you";
        if (metres < 2f)
            return Loc.GetString("wg-contract-bearing-here", ("from", from));

        return Loc.GetString("wg-contract-bearing", ("metres", (int) MathF.Round(metres)),
            ("direction", Loc.GetString(Directions[CompassIndex(offset, out _)])), ("from", from));
    }

    /// <summary>For an errand or pest job under way: which way its pad, or its nearest pest, lies from a viewer.</summary>
    private string? FootBearing(WGContract contract, EntityUid viewer)
    {
        if (contract.Status != WGContractStatus.Active)
            return null;

        switch (Objective(contract))
        {
            case WGContractErrand when contract.Pad is { } pad && !TerminatingOrDeleted(pad):
                return BearingFrom(viewer, _transform.GetMapCoordinates(pad)) is { } toPad
                    ? Loc.GetString("wg-contract-bearing-pad", ("bearing", toPad))
                    : null;
            case WGContractPests:
            {
                var at = _transform.GetMapCoordinates(viewer);
                var nearest = PestsLeft(contract)
                    .Select(pest => _transform.GetMapCoordinates(pest))
                    .Where(spot => spot.MapId == at.MapId)
                    .OrderBy(spot => (spot.Position - at.Position).LengthSquared())
                    .FirstOrDefault();
                return nearest.MapId == at.MapId && BearingFrom(viewer, nearest) is { } toPest
                    ? Loc.GetString("wg-contract-bearing-pest", ("bearing", toPest))
                    : null;
            }
        }

        return SearchBearing(contract, viewer);
    }

    /// <summary>What an errand's holder is told on signing: where the cargo is and which way the pad lies from it.</summary>
    private string? ErrandStarted(WGContract contract)
    {
        if (Objective(contract) is not WGContractErrand || contract.Pad is not { } pad || contract.Destination is not { } station
            || contract.Items.FirstOrDefault(item => !TerminatingOrDeleted(item)) is not { Valid: true } cargo)
            return null;

        var place = PadPlace(pad, station);
        return BearingFrom(cargo, _transform.GetMapCoordinates(pad), fromBoard: true) is { } bearing
            ? Loc.GetString("wg-contract-errand-started", ("place", place), ("bearing", bearing))
            : null;
    }

    /// <summary>
    /// Whether a body is aboard a ship it could fly, one that is no contractor's station, at least so far from a station.
    /// </summary>
    private bool Launched(EntityUid body, EntityUid? station, float distance)
    {
        if (Transform(body).GridUid is not { } grid || !FlyableShip(grid))
            return false;

        return station is not { } home || SiteDistance(home, _transform.GetMapCoordinates(body)) >= distance;
    }

    /// <summary>Whether a grid is a flyable ship and no contractor's station.</summary>
    private bool FlyableShip(EntityUid grid)
    {
        if (!HasComp<ShuttleComponent>(grid))
            return false;

        if (_station.GetOwningStation(grid) is { } owner && ContractorHomes().ContainsValue(owner))
            return false;

        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out _, out var consoleXform))
        {
            if (consoleXform.GridUid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Whether a body stands on the ground of one of the sector's worlds that contracts go to.</summary>
    private bool Landed(EntityUid body)
    {
        return Transform(body).MapUid is { } ground && GroundWorld(ground) is { } world && !ExcludedWorlds.Contains(world);
    }
}

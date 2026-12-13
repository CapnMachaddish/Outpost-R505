using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>
/// Road sweeps: a sweep with a planet sends the crew down one stretch of a world's roads, reaching its points in order
/// on foot or at the wheel. A reached point may set off an ambush or turn up a cache.
/// </summary>
public sealed partial class WGContractSystem
{
    /// <summary>Fewest road tiles between two points; a world whose roads are too short for that gets no road sweep.</summary>
    public const int MinRoadSpacing = 16;

    /// <summary>Random starts tried for the stretch of road a sweep follows.</summary>
    private const int RoadRouteTries = 8;

    /// <summary>Offsets along the stretch tried for points that all keep clear of sites and tunnels.</summary>
    private const int RoadPlacementTries = 8;

    /// <summary>The longest stretch of road followed from one start, each way.</summary>
    private const int MaxRoadRoute = 1500;

    /// <summary>Tiles round a point held loaded while it is the next one: enough for an ambush to stand on.</summary>
    private const int RoadHoldRadius = NativeMax + 4;

    /// <summary>Tiles from a point a cache is set down at.</summary>
    private const int CacheMin = 2;

    private const int CacheMax = 5;

    /// <summary>Picks the world a road sweep is posted for and fixes its count and pay.</summary>
    private bool RollRoadSweep(WGContract contract, WGContractSweep sweep, WGContractPlanet planet)
    {
        contract.Count = _random.Next(sweep.Points.X, Math.Max(sweep.Points.X, sweep.Points.Y) + 1);

        // A chain link stays on the world its last link was on, if that world has the roads for it.
        contract.PreferredSite = null;
        if (contract.PlanetGround is not { } held || contract.PlanetWorld is not { } world || !WorldAllowed(planet, world)
            || !HasRoads(held, contract.Count))
        {
            var grounds = RoadGrounds(planet, contract.Count);
            if (grounds.Count == 0)
                return false;

            var picked = _random.Pick(grounds);
            contract.PlanetGround = picked.Ground;
            contract.PlanetWorld = picked.World;
        }

        // An estimate for the board; the drive is measured once the points are picked.
        contract.Distance = (contract.Count - 1) * sweep.RoadSpacing;
        contract.Reward += sweep.PerPoint * contract.Count;
        return true;
    }

    /// <summary>Ground maps of the allowed worlds whose roads can carry a sweep of this many points, by surface.</summary>
    private List<(EntityUid Ground, string World)> RoadGrounds(WGContractPlanet planet, int count)
    {
        var grounds = new List<(EntityUid, string)>();
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            string world = network.Surface;
            if (WorldAllowed(planet, world) && HasRoads(network.GroundMap, count))
                grounds.Add((network.GroundMap, world));
        }

        return grounds;
    }

    /// <summary>Whether a ground's roads are laid and long enough for a sweep of this many points.</summary>
    private bool HasRoads(EntityUid ground, int count)
    {
        return !TerminatingOrDeleted(ground) && TryComp<WGPlanetPoiComponent>(ground, out var record) && record.NetworkReady
               && record.Centreline.Count >= MinRoadSpacing * Math.Max(0, count - 1) + 1;
    }

    /// <summary>Picks a road sweep's points along one stretch of its world's roads and holds the ground round the first.</summary>
    private bool StartRoadSweep(WGContract contract, WGContractSweep sweep, WGContractPlanet planet)
    {
        contract.Points.Clear();
        contract.Logged.Clear();

        // The world picked at posting may have gone since; another allowed one will do.
        if (contract.PlanetGround is not { } posted || !HasRoads(posted, contract.Count))
        {
            var grounds = RoadGrounds(planet, contract.Count);
            if (grounds.Count == 0)
                return false;

            var picked = _random.Pick(grounds);
            contract.PlanetGround = picked.Ground;
            contract.PlanetWorld = picked.World;
        }

        var ground = contract.PlanetGround!.Value;
        if (!TryComp<WGPlanetPoiComponent>(ground, out var record) || !TryComp<MapGridComponent>(ground, out var grid)
            || RoadPoints(record, contract.Count, sweep.RoadSpacing) is not { } route)
            return false;

        foreach (var tile in route.Tiles)
        {
            contract.Points.Add(_transform.ToMapCoordinates(_map.GridTileToLocal(ground, grid, tile)));
        }

        contract.Site = contract.Points[0];
        contract.Distance = route.Metres;
        HoldRoadPoint(contract, 0);
        return true;
    }

    /// <summary>
    /// Road tiles for a sweep's points, in driving order along one stretch of a world's roads: the longest of a few
    /// stretches followed from random starts, the points spread along it clear of sites and tunnels, the end nearer the
    /// landing zone first. Null if no stretch is long enough. Also gives the metres of road from the first to the last.
    /// </summary>
    private (List<Vector2i> Tiles, float Metres)? RoadPoints(WGPlanetPoiComponent record, int count, int spacing)
    {
        var road = record.Centreline.Where(record.RoadTiles.Contains).ToHashSet();
        if (road.Count == 0 || count < 1)
            return null;

        var starts = road.ToList();
        var need = Math.Max(MinRoadSpacing, spacing) * (count - 1) + 1;
        var stretch = new List<Vector2i>();
        for (var attempt = 0; attempt < RoadRouteTries && stretch.Count < need; attempt++)
        {
            // Both ways from the start, so a start on a short spur still finds the road it joins.
            var start = _random.Pick(starts);
            var ahead = TraceRoadStretch(road, start, new HashSet<Vector2i>());
            var behind = TraceRoadStretch(road, start, new HashSet<Vector2i>(ahead));
            behind.RemoveAt(0);
            behind.Reverse();
            behind.AddRange(ahead);
            if (behind.Count > stretch.Count)
                stretch = behind;
        }

        // A short road gets its points closer together, down to the least spacing.
        var step = count > 1 ? Math.Min(Math.Max(MinRoadSpacing, spacing), (stretch.Count - 1) / (count - 1)) : 0;
        if (count > 1 && step < MinRoadSpacing)
            return null;

        // A point inside a site or a tunnel would stand where a crew can't see what waits, or on another contract's ground.
        var tunnels = record.Tunnels.SelectMany(tunnel => tunnel).ToHashSet();
        bool Open(Vector2i tile) => !tunnels.Contains(tile) && !record.Sites.Any(site => site.Bounds.Contains(tile));

        var span = step * (count - 1);
        var slack = Math.Max(1, step / 3);
        for (var attempt = 0; attempt < RoadPlacementTries; attempt++)
        {
            var offset = _random.Next(0, stretch.Count - span);
            var indices = new List<int>();
            for (var i = 0; i < count; i++)
            {
                var at = offset + i * step;
                int? found = null;
                for (var shift = 0; shift <= slack && found == null; shift++)
                {
                    if (at + shift < stretch.Count && Open(stretch[at + shift]))
                        found = at + shift;
                    else if (at - shift >= 0 && Open(stretch[at - shift]))
                        found = at - shift;
                }

                if (found is not { } index || indices.Count > 0 && index - indices[^1] < MinRoadSpacing)
                    break;

                indices.Add(index);
            }

            if (indices.Count < count)
                continue;

            var metres = 0f;
            for (var i = indices[0]; i < indices[^1]; i++)
            {
                metres += (stretch[i + 1] - stretch[i]).Length;
            }

            var tiles = indices.Select(i => stretch[i]).ToList();
            if (Vector2.Distance(tiles[^1], record.RoamerCentre) < Vector2.Distance(tiles[0], record.RoamerCentre))
                tiles.Reverse();

            return (tiles, metres);
        }

        return null;
    }

    /// <summary>Follows the road's centreline from a tile as far as it goes past the tiles visited: straight on where it can, a random way at a junction.</summary>
    private List<Vector2i> TraceRoadStretch(HashSet<Vector2i> road, Vector2i start, HashSet<Vector2i> visited)
    {
        var route = new List<Vector2i> { start };
        visited.Add(start);
        var heading = Vector2.Zero;
        var here = start;
        while (route.Count < MaxRoadRoute)
        {
            Vector2i? best = null;
            var bestScore = float.MinValue;
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    var next = here + new Vector2i(x, y);
                    if (next == here || visited.Contains(next) || !road.Contains(next))
                        continue;

                    var score = Vector2.Dot(Vector2.Normalize(new Vector2(x, y)), heading) + _random.NextFloat(0f, 0.5f);
                    if (score <= bestScore)
                        continue;

                    best = next;
                    bestScore = score;
                }
            }

            if (best is not { } chosen)
                break;

            heading = Vector2.Normalize(chosen - here);
            here = chosen;
            visited.Add(here);
            route.Add(here);
        }

        return route;
    }

    /// <summary>Logs a road sweep's next point once a crewmate on foot, or a vehicle one drives, is within range of it.</summary>
    private void CheckRoadSweep(WGContract contract, WGContractSweep sweep)
    {
        var index = Enumerable.Range(0, contract.Points.Count).FirstOrDefault(i => !contract.Logged.Contains(i), -1);
        if (index < 0)
        {
            Complete(contract);
            return;
        }

        var point = contract.Points[index];
        if (!CrewBodies(contract).Any(body => Near(body, point, sweep.Range)
                || TryComp<RMCVehicleOperatorComponent>(body, out var driving) && driving.Vehicle is { } vehicle
                && Near(vehicle, point, sweep.Range)))
            return;

        contract.Logged.Add(index);
        _dirty = true;
        if (contract.User is { } user && contract.Logged.Count < contract.Points.Count)
            Tell(new WGContractHolder(user, contract.Character), Loc.GetString("wg-contract-point-logged",
                ("title", Title(contract)), ("done", contract.Logged.Count), ("count", contract.Points.Count)));

        RoadEvent(contract, sweep, point);
        if (contract.Logged.Count >= contract.Points.Count)
        {
            Complete(contract);
            return;
        }

        HoldRoadPoint(contract, index + 1);
    }

    /// <summary>What a reached point turns up: maybe an ambush, else maybe a cache.</summary>
    private void RoadEvent(WGContract contract, WGContractSweep sweep, MapCoordinates point)
    {
        if (contract.PlanetGround is not { } ground || !TryComp<MapGridComponent>(ground, out var grid))
            return;

        var tile = _map.WorldToTile(ground, grid, point.Position);
        var roll = _random.NextFloat();
        string? message = null;
        if (roll < sweep.AmbushChance)
        {
            if (RoadAmbush(contract, sweep, (ground, grid), tile) > 0)
                message = "wg-contract-road-ambush";
        }
        else if (roll < sweep.AmbushChance + sweep.CacheChance && _proto.HasIndex(sweep.Cache)
                 && GroundAround((ground, grid), tile, CacheMin, CacheMax) is { Count: > 0 } spots)
        {
            contract.Spawned.Add(Spawn(sweep.Cache, _map.GridTileToLocal(ground, grid, _random.Pick(spots))));
            message = "wg-contract-road-cache";
        }

        if (message != null && contract.User is { } user)
            Tell(new WGContractHolder(user, contract.Character), Loc.GetString(message, ("title", Title(contract))));
    }

    /// <summary>
    /// Sets an ambush round a point: the template's own attackers, else the world's wildlife as a site of the contract's
    /// tier would have it. Returns how many were placed.
    /// </summary>
    private int RoadAmbush(WGContract contract, WGContractSweep sweep, Entity<MapGridComponent> grid, Vector2i tile)
    {
        var attackers = new List<Robust.Shared.Prototypes.EntProtoId>();
        if (sweep.Ambush.Count > 0)
        {
            foreach (var spawn in sweep.Ambush)
            {
                var count = _random.Next(spawn.Count.X, Math.Max(spawn.Count.X, spawn.Count.Y) + 1);
                for (var i = 0; i < count; i++)
                {
                    attackers.Add(spawn.Entity);
                }
            }
        }
        else if (sweep.Planet is { } planet && contract.PlanetWorld is { } world && FaunaFor(world) is { Light.Count: > 0 } fauna)
        {
            var tier = _proto.Index(contract.Prototype).Tier;
            var heavyChance = tier switch { <= 1 => 0f, 2 => 0.3f, 3 => 0.6f, _ => 0.75f };
            var count = _random.Next(planet.Hostiles.X, Math.Max(planet.Hostiles.X, planet.Hostiles.Y) + 1);
            for (var i = 0; i < count; i++)
            {
                attackers.Add(_random.Pick(fauna.Heavy.Count > 0 && _random.Prob(heavyChance) ? fauna.Heavy : fauna.Light));
            }
        }

        var spots = GroundAround(grid, tile, NativeMin, NativeMax);
        if (attackers.Count == 0 || spots.Count == 0)
            return 0;

        _random.Shuffle(spots);
        for (var i = 0; i < attackers.Count; i++)
        {
            var uid = Spawn(attackers[i], _map.GridTileToLocal(grid, grid.Comp, spots[i % spots.Count]));
            // Contract hostiles are not ghost roles.
            RemComp<GhostTakeoverAvailableComponent>(uid);
            RemComp<GhostRoleComponent>(uid);
            contract.Spawned.Add(uid);
        }

        return attackers.Count;
    }

    /// <summary>Clear, dry ground tiles between two distances from a tile.</summary>
    private List<Vector2i> GroundAround(Entity<MapGridComponent> grid, Vector2i tile, int min, int max)
    {
        var biome = CompOrNull<BiomeComponent>(grid);
        var tiles = new List<Vector2i>();
        for (var x = -max; x <= max; x++)
        {
            for (var y = -max; y <= max; y++)
            {
                var offset = new Vector2i(x, y);
                var at = tile + offset;
                if (offset.Length < min || offset.Length > max || !IsClearTile(grid, grid.Comp, at)
                    || biome != null && _biome.WgIsWater((grid.Owner, biome), at))
                    continue;

                tiles.Add(at);
            }
        }

        return tiles;
    }

    /// <summary>Holds the ground round a road sweep's point loaded, letting the last point's go.</summary>
    private void HoldRoadPoint(WGContract contract, int index)
    {
        ReleaseRoadChunks(contract);
        if (contract.PlanetGround is not { } ground || index >= contract.Points.Count
            || !TryComp<BiomeComponent>(ground, out var biome) || !TryComp<MapGridComponent>(ground, out var grid))
            return;

        var tile = _map.WorldToTile(ground, grid, contract.Points[index].Position);
        var reach = new Vector2i(RoadHoldRadius, RoadHoldRadius);
        contract.HeldChunks = _biome.WgHoldArea((ground, biome, grid), new Box2i(tile - reach, tile + reach + Vector2i.One));
    }

    /// <summary>
    /// For the next link of a chain after a road sweep: the free site on its world nearest where the sweep ended; null
    /// for any other contract or if none is free.
    /// </summary>
    private int? SweepEndSite(WGContract contract)
    {
        if (_proto.Index(contract.Prototype).Objective is not WGContractSweep { Planet: not null } || contract.Points.Count == 0
            || contract.PlanetGround is not { } ground || !TryComp<WGPlanetPoiComponent>(ground, out var record)
            || !TryComp<MapGridComponent>(ground, out var grid))
            return null;

        var end = _map.WorldToTile(ground, grid, contract.Points[^1].Position);
        int? best = null;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < record.Sites.Count; i++)
        {
            var site = record.Sites[i];
            if (site is not { Expeditions: true, ExpeditionClaim: null, ContractClaim: null, City: false })
                continue;

            var distance = ((site.Bounds.BottomLeft + site.Bounds.TopRight) / 2 - end).Length;
            if (distance >= bestDistance)
                continue;

            best = i;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>Lets the chunks a road sweep holds go, but for those another contract or an expedition still holds.</summary>
    private void ReleaseRoadChunks(WGContract contract)
    {
        if (contract.PlanetGround is { } ground && contract.HeldChunks.Count > 0)
        {
            var shared = _contracts.Values.Where(c => c != contract && c.CavernGrid == null && c.PlanetGround == ground)
                .SelectMany(c => c.HeldChunks).Concat(_salvage.WgHeldChunksOn(ground)).ToHashSet();
            _biome.WgReleaseChunks(ground, contract.HeldChunks.Where(chunk => !shared.Contains(chunk)));
        }

        contract.HeldChunks.Clear();
    }

    /// <summary>
    /// Ends a road sweep's hold on the world: its ground goes back to the unloader, and what its points turned up goes
    /// unless a living player is near enough to see it.
    /// </summary>
    private void ReleaseRoad(WGContract contract)
    {
        if (_proto.Index(contract.Prototype).Objective is not WGContractSweep { Planet: not null })
            return;

        ReleaseRoadChunks(contract);
        foreach (var uid in contract.Spawned)
        {
            if (!TerminatingOrDeleted(uid) && !PlayerNear(_transform.GetMapCoordinates(uid), SiteKeepRange, living: true))
                QueueDel(uid);
        }

        contract.Spawned.Clear();
    }

    /// <summary>How the board and app show a road sweep, but for its location line.</summary>
    private void ViewRoadSweep(WGContract contract, WGContractView view, bool active)
    {
        view.Site = WGContractSite.Planet;
        if (!active)
        {
            view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-road-count",
                ("count", contract.Count)), false));
            return;
        }

        if (NextPoint(contract) is { } next)
            view.Coordinates = next.Position;
        for (var i = 0; i < contract.Points.Count; i++)
        {
            var p = contract.Points[i].Position;
            view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-road",
                ("x", (int) p.X), ("y", (int) p.Y)), contract.Logged.Contains(i)));
        }
    }

    /// <summary>A road sweep's location line: its world, how many points and how far they run.</summary>
    private string RoadLocation(WGContract contract, bool active)
    {
        var world = contract.PlanetGround is { } ground && !TerminatingOrDeleted(ground)
            ? Name(ground)
            : Loc.GetString("wg-contract-world-unknown");
        return Loc.GetString("wg-contract-location-road", ("world", world), ("count", contract.Count),
            ("km", Km(contract.Distance)), ("active", active));
    }
}

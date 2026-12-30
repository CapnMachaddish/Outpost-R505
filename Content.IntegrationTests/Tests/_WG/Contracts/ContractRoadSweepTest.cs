#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// Road sweeps on a real world with roads: the points lie in order on one connected road, walking or driving to each in
/// turn completes it, a point can set off an ambush of the world's wildlife or turn up a cache, and what the points
/// turned up goes with the contract unless a player is there to see it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractRoadSweepTest
{
    [TestPrototypes]
    private const string Prototypes = @"
# Asclepiu's dungeons joined by roads.
- type: wgPlanetPoiTable
  id: WGPoisRoadSweepTest
  minCount: 3
  maxCount: 3
  spacing: 32
  edgeMargin: 56
  centreClear: 24
  footprint: 24
  roads:
    tile: RMCPlanetHybrisaAsphalt
    width: 5
  entries:
  - dungeon: WGPoiAsclepiuResearch
    name: wg-poi-asclepiu-research
    minCount: 1
    maxCount: 1
  - dungeon: WGPoiAsclepiuClinic
    name: wg-poi-asclepiu-clinic
    minCount: 1
    maxCount: 1
  - dungeon: WGPoiAsclepiuDorms
    name: wg-poi-asclepiu-dorms
    minCount: 1
    maxCount: 1

# Weight 0: posted only by the test. Short spacing, as the test world's roads are short.
- type: wgContract
  id: WGContractRoadSweepTestQuiet
  contractor: WGContractorCaelMarshals
  category: Bounty
  tier: 2
  title: wg-contract-marshals-road-patrol
  briefing: wg-contract-marshals-road-patrol-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  objective: !type:WGContractSweep
    points: 3, 3
    range: 6
    roadSpacing: 24
    planet:
      worlds: [ WGSurfaceAsclepiu ]

- type: wgContract
  id: WGContractRoadSweepTestAmbush
  contractor: WGContractorCaelMarshals
  category: Bounty
  tier: 2
  title: wg-contract-marshals-road-patrol
  briefing: wg-contract-marshals-road-patrol-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  objective: !type:WGContractSweep
    points: 3, 3
    range: 6
    roadSpacing: 24
    ambushChance: 1
    planet:
      worlds: [ WGSurfaceAsclepiu ]
      hostiles: 2, 2

- type: wgContract
  id: WGContractRoadSweepTestCache
  contractor: WGContractorCaelMarshals
  category: Bounty
  tier: 2
  title: wg-contract-marshals-road-patrol
  briefing: wg-contract-marshals-road-patrol-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  objective: !type:WGContractSweep
    points: 2, 2
    range: 6
    roadSpacing: 24
    cacheChance: 1
    planet:
      worlds: [ WGSurfaceAsclepiu ]

# The frontier recon chain's first link, on the test world's short roads.
- type: wgContract
  id: WGContractRoadSweepTestRecon
  contractor: WGContractorColonialDevelopment
  category: Science
  tier: 2
  title: wg-contract-recon-road
  briefing: wg-contract-recon-road-brief
  reward: 1000, 1000
  minutes: 60
  weight: 0
  followUp: WGContractReconDen
  objective: !type:WGContractSweep
    points: 2, 2
    range: 6
    roadSpacing: 24
    planet:
      worlds: [ WGSurfaceAsclepiu ]
";

    /// <summary>Metres from a point an ambusher may stand: the ambush ring's outer edge, and a little for tile centres.</summary>
    private const float AmbushReach = 17f;

    [Test]
    public async Task RoadSweepRunsAlongOneRoad()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var networks = server.System<WGPlanetNetworkSystem>();
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var vehicles = entMan.System<RMCVehicleSystem>();
        var markerPosition = typeof(WGContractSystem).GetMethod("MarkerPosition", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, 160);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 1000f);
            server.CfgMan.SetCVar(PlanetCVars.PoiTable, "WGPoisRoadSweepTest");
            server.CfgMan.SetCVar(PlanetCVars.PlanetExpeditions, false);
            // Ambushers stand still; this is about where they are placed and when they go, not the fight.
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });

        // The holder waits at the station through preload and returns there while driving.
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var layers = new List<EntityUid>();
        EntityUid central = default, board = default, mob = default;
        WGContractHolder holder = default;

        await server.WaitPost(() =>
        {
            var built = networks.BuildNetwork(proto.Index<WGPlanetSurfacePrototype>(PlanetFixture.SurfaceProto), new Vector2(20000f, 0f), "Asclepiu", null);
            Assert.That(built, Is.Not.Null, "The test world failed to build.");
            layers.AddRange(entMan.GetComponent<WGPlanetNetworkComponent>(built!.Value).Layers);

            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Patroller");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
        });

        var ground = layers[0];
        EntityUid tug = default;

        // A bend can put consecutive points within one another's radius. Move on before the next two-second check.
        async Task WaitForPoint(WGContract contract, int index)
        {
            for (var ticks = 0; ticks < 150 && !contract.Logged.Contains(index); ticks += 5)
                await pair.RunTicksSync(5);
        }

        // Puts the holder on the world's ground at a point, on foot.
        void Walk(MapCoordinates point)
        {
            xforms.SetCoordinates(mob, new EntityCoordinates(ground, point.Position));
        }

        // Sends the holder back to the station and drives the tug to a point: only the vehicle is there.
        void Drive(MapCoordinates point)
        {
            xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            if (!entMan.EntityExists(tug))
                tug = entMan.SpawnAttachedTo("WGLuggageTug", new EntityCoordinates(ground, point.Position));
            else
                xforms.SetCoordinates(tug, new EntityCoordinates(ground, point.Position));

            var vehicle = entMan.GetComponent<RMCVehicleComponent>(tug);
            if (vehicle.Operator != mob)
                Assert.That(vehicles.TrySetOperator((tug, vehicle), mob), Is.True, "The holder could not take the tug's wheel.");
        }

        try
        {
            for (var i = 0; i < 600 && !entMan.HasComponent<WGPlanetPreloadedComponent>(ground); i++)
            {
                await pair.RunTicksSync(10);
            }

            Assert.That(entMan.HasComponent<WGPlanetPreloadedComponent>(ground), Is.True, "The ground never finished preloading.");
            var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
            var grid = entMan.GetComponent<MapGridComponent>(ground);
            Assert.That(record.NetworkReady, Is.True, "The world's sites were never placed.");
            Assert.That(record.Centreline, Is.Not.Empty, "The test world has no roads.");

            // The points lie on one connected road, the first held loaded and marked.
            WGContract sweep = default!;
            await server.WaitAssertion(() =>
            {
                sweep = Take(contracts, mob, board, "WGContractRoadSweepTestQuiet");
                Assert.That(sweep.PlanetGround, Is.EqualTo(ground));
                Assert.That(sweep.PlanetWorld, Is.EqualTo(PlanetFixture.SurfaceProto));
                Assert.That(sweep.PlanetSite, Is.Null, "A road sweep claimed a site.");
                Assert.That(sweep.Points, Has.Count.EqualTo(3));

                var groundMap = entMan.GetComponent<TransformComponent>(ground).MapID;
                var tiles = sweep.Points.Select(p => maps.WorldToTile(ground, grid, p.Position)).ToList();
                foreach (var (point, tile) in sweep.Points.Zip(tiles))
                {
                    Assert.That(point.MapId, Is.EqualTo(groundMap), "A point is off the world's ground.");
                    Assert.That(record.RoadTiles, Does.Contain(tile), $"The point at {tile} is not on a road.");
                    Assert.That(record.Centreline, Does.Contain(tile), $"The point at {tile} is not down the middle of the road.");
                    Assert.That(record.Sites.Any(s => s.Bounds.Contains(tile)), Is.False, $"The point at {tile} is inside a site.");
                }

                Assert.That(tiles.Distinct().Count(), Is.EqualTo(tiles.Count), "Two points share a tile.");
                Assert.That(OnOneRoad(record, tiles), Is.True, "The points are not on one connected road.");
                Assert.That(sweep.HeldChunks, Is.Not.Empty, "The first point's ground is not held.");
                Assert.That((MapCoordinates?) markerPosition.Invoke(contracts, new object[] { sweep }), Is.EqualTo(sweep.Points[0]),
                    "The waypoint is not on the first point.");

                var view = contracts.View(sweep);
                Assert.That(view.Site, Is.EqualTo(WGContractSite.Planet));
                Assert.That(view.Location, Does.Contain(entMan.GetComponent<MetaDataComponent>(ground).EntityName));
                Assert.That(view.Objectives, Has.Count.EqualTo(3));

                Walk(sweep.Points[0]);
            });
            await WaitForPoint(sweep, 0);

            // Walked to the first; the waypoint moves on. Driven to the second.
            await server.WaitAssertion(() =>
            {
                Assert.That(sweep.Logged, Is.EquivalentTo(new[] { 0 }), "Walking to the first point did not log it.");
                Assert.That(sweep.Status, Is.EqualTo(WGContractStatus.Active));
                Assert.That((MapCoordinates?) markerPosition.Invoke(contracts, new object[] { sweep }), Is.EqualTo(sweep.Points[1]),
                    "The waypoint did not move on to the next point.");
                Drive(sweep.Points[1]);
            });
            await WaitForPoint(sweep, 1);

            // Walked to the last, which completes it and lets the ground go.
            await server.WaitAssertion(() =>
            {
                Assert.That(sweep.Logged, Is.EquivalentTo(new[] { 0, 1 }), "Driving to the second point did not log it.");
                vehicles.TryRemoveOperator((tug, entMan.GetComponent<RMCVehicleComponent>(tug)));
                Walk(sweep.Points[2]);
            });
            await pair.RunTicksSync(150);
            await server.WaitAssertion(() =>
            {
                Assert.That(sweep.Status, Is.EqualTo(WGContractStatus.Completed), "Reaching every point did not complete it.");
                Assert.That(sweep.HeldChunks, Is.Empty, "The finished sweep still holds ground.");
            });

            // Every point sets off an ambush of the world's wildlife round it; with no player there, they go with the contract.
            WGContract ambush = default!;
            var fauna = proto.EnumeratePrototypes<WGContractWorldFaunaPrototype>().Single(f => f.World == PlanetFixture.SurfaceProto);
            var ambushers = new List<EntityUid>();
            await server.WaitAssertion(() =>
            {
                ambush = Take(contracts, mob, board, "WGContractRoadSweepTestAmbush");
                Walk(ambush.Points[0]);
            });
            await WaitForPoint(ambush, 0);
            await server.WaitAssertion(() =>
            {
                Assert.That(ambush.Logged, Is.EquivalentTo(new[] { 0 }));
                Assert.That(ambush.Spawned, Has.Count.EqualTo(2), "The first point set off no ambush.");
                foreach (var uid in ambush.Spawned)
                {
                    var id = entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID;
                    Assert.That(fauna.Light.Concat(fauna.Heavy).Any(m => m.Id == id), Is.True, $"{id} is not Asclepiu wildlife.");
                    Assert.That(entMan.HasComponent<GhostRoleComponent>(uid), Is.False, $"The ambusher {id} is a ghost role.");
                    var at = xforms.GetMapCoordinates(uid);
                    Assert.That(at.MapId, Is.EqualTo(ambush.Points[0].MapId));
                    Assert.That(Vector2.Distance(at.Position, ambush.Points[0].Position), Is.LessThanOrEqualTo(AmbushReach),
                        "An ambusher was set down far from its point.");
                }

                Drive(ambush.Points[1]);
            });
            await WaitForPoint(ambush, 1);
            await server.WaitAssertion(() =>
            {
                Assert.That(ambush.Logged, Is.EquivalentTo(new[] { 0, 1 }));
                Assert.That(ambush.Spawned, Has.Count.EqualTo(4), "The second point set off no ambush.");
                // Read before the last point completes it and its cleanup clears the list.
                ambushers.AddRange(ambush.Spawned);
                Drive(ambush.Points[2]);
            });
            await pair.RunTicksSync(150);
            await server.WaitAssertion(() =>
            {
                Assert.That(ambush.Status, Is.EqualTo(WGContractStatus.Completed));
                Assert.That(ambush.Spawned, Is.Empty);
                Assert.That(ambushers.All(uid => !entMan.EntityExists(uid)), Is.True,
                    "Ambushers no player could see outlived the contract.");
                vehicles.TryRemoveOperator((tug, entMan.GetComponent<RMCVehicleComponent>(tug)));
            });

            // A point turns up a cache beside it; given up with the holder standing there, the cache stays.
            WGContract cache = default!;
            await server.WaitAssertion(() =>
            {
                cache = Take(contracts, mob, board, "WGContractRoadSweepTestCache");
                Walk(cache.Points[0]);
            });
            await WaitForPoint(cache, 0);
            EntityUid crate = default;
            await server.WaitAssertion(() =>
            {
                var at = xforms.GetMapCoordinates(mob);
                Assert.That(cache.Logged, Is.EquivalentTo(new[] { 0 }),
                    $"Walking to the cache sweep's first point did not log it: {cache.Status}, holder " +
                    $"{(entMan.System<MobStateSystem>().IsAlive(mob) ? "alive" : "down")} on {at.MapId}, " +
                    $"{Vector2.Distance(at.Position, cache.Points[0].Position):F1} m from the point on {cache.Points[0].MapId}.");
                Assert.That(cache.Spawned, Has.Count.EqualTo(1), "The point turned up no cache.");
                crate = cache.Spawned[0];
                Assert.That(entMan.GetComponent<MetaDataComponent>(crate).EntityPrototype!.ID, Is.EqualTo("WGContractRoadsideCache"));
                Assert.That(Vector2.Distance(xforms.GetMapCoordinates(crate).Position, cache.Points[0].Position), Is.LessThanOrEqualTo(6f),
                    "The cache was set down far from its point.");
                Assert.That(contracts.TryAbandon(holder, cache.Id), Is.True);
            });
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.EntityExists(crate), Is.True, "The cache went with the contract while the holder stood by it.");
                Assert.That(cache.Spawned, Is.Empty);
                Assert.That(cache.HeldChunks, Is.Empty, "The abandoned sweep still holds ground.");
            });

            // Frontier recon: the den link is held on the free site nearest where the sweep ended, and the black box
            // link on the den's own site.
            await server.WaitAssertion(() =>
            {
                var recon = Take(contracts, mob, board, "WGContractRoadSweepTestRecon");
                var end = maps.WorldToTile(ground, grid, recon.Points[^1].Position);
                var nearest = Enumerable.Range(0, record.Sites.Count)
                    .Where(i => record.Sites[i] is { Expeditions: true, ExpeditionClaim: null, ContractClaim: null, City: false })
                    .OrderBy(i => ((record.Sites[i].Bounds.BottomLeft + record.Sites[i].Bounds.TopRight) / 2 - end).Length)
                    .First();
                ContractPlanetTest.Complete.Invoke(contracts, new object[] { recon });

                var den = contracts.All.Single(c => c.Prototype == "WGContractReconDen" && c.Status == WGContractStatus.Offered);
                Assert.That(den.ReservedFor, Is.EqualTo(holder.User), "The den link was not held for the crew.");
                Assert.That(den.PlanetGround, Is.EqualTo(ground), "The den link left the sweep's world.");
                Assert.That(den.PreferredSite, Is.EqualTo(nearest), "The den link is not on the site nearest where the sweep ended.");
                Assert.That(record.Sites[nearest].ContractClaim, Is.EqualTo(den.Home), "The den's site was not held for it.");

                den.Deposit = 0;
                Assert.That(contracts.ForceAccept(mob, den.Id, board), Is.True);
                Assert.That(den.PlanetSite, Is.EqualTo(nearest));
                ContractPlanetTest.Complete.Invoke(contracts, new object[] { den });

                var box = contracts.All.Single(c => c.Prototype == "WGContractReconBlackBox" && c.Status == WGContractStatus.Offered);
                Assert.That(box.PlanetGround, Is.EqualTo(ground), "The black box link left the den's world.");
                Assert.That(box.PreferredSite, Is.EqualTo(nearest), "The black box link is not on the den's site.");
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether every tile is reached from the first along the road's centreline.</summary>
    private static bool OnOneRoad(WGPlanetPoiComponent record, List<Vector2i> tiles)
    {
        var seen = new HashSet<Vector2i> { tiles[0] };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(tiles[0]);
        while (queue.TryDequeue(out var tile))
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    var next = tile + new Vector2i(x, y);
                    if (record.Centreline.Contains(next) && record.RoadTiles.Contains(next) && seen.Add(next))
                        queue.Enqueue(next);
                }
            }
        }

        return tiles.All(seen.Contains);
    }

    /// <summary>Posts an offer, waives its deposit and takes it through the board's checks.</summary>
    private static WGContract Take(WGContractSystem contracts, EntityUid mob, EntityUid board, string id)
    {
        var offer = contracts.PostOffer(id)!;
        Assert.That(offer, Is.Not.Null, $"{id} could not be posted.");
        offer.Deposit = 0;
        Assert.That(contracts.TryAccept(mob, offer.Id, board), Is.Null, $"{id} was not accepted.");
        return offer;
    }
}

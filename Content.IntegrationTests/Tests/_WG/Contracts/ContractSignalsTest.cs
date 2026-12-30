#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Content.Shared._WG.PlanetSignals;
using Content.Shared._WG.Waypoints;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// A planetside contract's crew ships: each gets its waypoint on the map it is on (the world on the sector map, the
/// site on any of the world's layers), and the site's planet signal names the ships with one.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractSignalsTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: wgPlanetPoiTable
  id: WGPoisContractSignalsTest
  minCount: 1
  maxCount: 1
  spacing: 32
  edgeMargin: 56
  centreClear: 24
  footprint: 24
  entries:
  - dungeon: WGPoiAsclepiuResearch
    name: wg-poi-asclepiu-research
";

    [Test]
    public async Task CrewShipsFindTheirSite()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var maps = entMan.System<SharedMapSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var updateMarkers = typeof(WGContractSystem).GetMethod("UpdateMarkers", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var markerPosition = typeof(WGContractSystem).GetMethod("MarkerPosition", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, 128);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 1000f);
            server.CfgMan.SetCVar(PlanetCVars.PoiTable, "WGPoisContractSignalsTest");
            server.CfgMan.SetCVar(PlanetCVars.PlanetExpeditions, false);
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });

        var stations = await pair.CreateTestMap();
        var (layers, body, bodyMap) = await PlanetFixture.BuildOwnedStack(pair);
        var ground = layers[0];
        EntityUid board = default, mob = default, sector = default, orbit = default;
        WGContract contract = default!;

        try
        {
            await PlanetBoundsTest.WaitPreloaded(pair, ground);
            await server.WaitPost(() =>
            {
                Assert.That(entMan.GetComponent<WGPlanetPoiComponent>(ground).NetworkReady, Is.True, "The world's sites were never placed.");

                var central = ContractFlowTest.Station(server, stations, Vector2.Zero, "Frontier");
                board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
                mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
                var minds = entMan.System<SharedMindSystem>();
                var mind = minds.CreateMind(pair.Player!.UserId, "Test Prospector");
                minds.TransferTo(mind.Owner, mob);

                var offer = contracts.PostOffer("WGContractMarshalsPlanetDens");
                Assert.That(offer, Is.Not.Null, "The planetside contract could not be posted.");
                offer!.Deposit = 0;
                Assert.That(contracts.ForceAccept(mob, offer.Id, board), Is.True, "The planetside contract did not start.");
                contract = offer;
                Assert.That(contract.PlanetGround, Is.EqualTo(ground), "The contract is not on the test world.");
                Assert.That(contract.PlanetSite, Is.Not.Null, "The contract holds no site.");

                // Out on the sector map, past the world's well, and parked in its orbit.
                var network = entMan.GetComponent<WGPlanetNetworkComponent>(entMan.GetEntity(
                    entMan.GetComponent<WGSectorPlanetComponent>(body).Network!.Value));
                sector = Ship(entMan.GetComponent<MapComponent>(bodyMap).MapId, new Vector2(5000f, 0f));
                orbit = Ship(entMan.GetComponent<MapComponent>(network.OrbitMap).MapId, network.Centre + new Vector2(40f, 40f));
            });

            await server.WaitAssertion(() =>
            {
                var at = (MapCoordinates) markerPosition.Invoke(contracts, new object[] { contract })!;
                Assert.That(at.MapId, Is.EqualTo(entMan.GetComponent<MapComponent>(ground).MapId), "The contract's target is not on the ground.");

                // On the sector map the waypoint points at the world.
                Board(sector);
                var onSector = Waypoint(sector);
                Assert.That(onSector.Map, Is.EqualTo(entMan.GetNetEntity(bodyMap)), "A ship on the sector map got no waypoint there.");
                Assert.That(onSector.Position, Is.EqualTo(xforms.GetWorldPosition(body)), "The sector waypoint does not point at the world.");

                // On the ground it points at the site.
                var landed = Ship(at.MapId, at.Position + new Vector2(80f, 80f));
                Board(landed);
                var onGround = Waypoint(landed);
                Assert.That(onGround.Map, Is.EqualTo(entMan.GetNetEntity(ground)), "A landed ship's waypoint is not on the ground.");
                Assert.That(onGround.Position, Is.EqualTo(at.Position), "A landed ship's waypoint does not point at the site.");

                // In orbit, the same spot on the orbit layer, which lines up with the ground.
                Board(orbit);
                var inOrbit = Waypoint(orbit);
                Assert.That(inOrbit.Map, Is.EqualTo(entMan.GetNetEntity(entMan.GetComponent<TransformComponent>(orbit).MapUid!.Value)),
                    "An orbiting ship's waypoint is not on the orbit layer.");
                Assert.That(inOrbit.Position, Is.EqualTo(at.Position), "An orbiting ship's waypoint is not over the site.");

                // One waypoint per ship, and the one out on the sector map stays where it was.
                Assert.That(Waypoint(sector), Is.EqualTo(onSector));
                Assert.That(contract.Markers.Keys, Is.EquivalentTo(new[] { sector, landed, orbit }));

                // A ship that is gone is no longer named on the site's signal.
                entMan.DeleteEntity(landed);
            });

            // Past one full two-second signal refresh.
            await PlanetFixture.RunWorldSeconds(pair, 2.5f);
            await server.WaitAssertion(() =>
            {
                Assert.That(contract.Status, Is.EqualTo(WGContractStatus.Active));
                var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
                var origin = entMan.GetComponent<WGPoiSignalComponent>(record.Sites[contract.PlanetSite!.Value].Signal).Origin;
                var signal = entMan.GetComponent<WGPlanetSignalsComponent>(body).Signals
                    .Single(s => s.Kind == WGPlanetSignalKind.Site && s.Position == origin);

                var crew = new List<NetEntity> { entMan.GetNetEntity(sector), entMan.GetNetEntity(orbit) };
                crew.Sort();
                Assert.That(signal.Contract, Is.EqualTo(crew), "The contract site's signal does not name the crew's ships.");
                Assert.That(signal.ContractOf(entMan.GetNetEntity(sector)), Is.True);
                Assert.That(signal.ContractOf(entMan.GetNetEntity(board)), Is.False);
                Assert.That(signal.Expedition, Is.Null, "A contract site was marked as an expedition's.");
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await server.WaitPost(() => entMan.DeleteEntity(bodyMap));
        await pair.CleanReturnAsync();

        // A deeded 3x3 hull whose middle tile is at a position.
        EntityUid Ship(MapId map, Vector2 at)
        {
            var grid = maps.CreateGridEntity(map);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                tiles.Add((new Vector2i(x, y), new Tile(tileDefs[PlanetFixture.FloorTile].TileId)));
            maps.SetTiles(grid.Owner, grid.Comp, tiles);
            xforms.SetLocalPosition(grid.Owner, at);
            entMan.AddComponent<ShuttleDeedComponent>(grid.Owner);
            return grid.Owner;
        }

        // Puts the holder aboard a ship and places the crew's waypoints.
        void Board(EntityUid ship)
        {
            xforms.SetCoordinates(mob, new EntityCoordinates(ship, 0.5f, 0.5f));
            updateMarkers.Invoke(contracts, null);
        }

        WGWaypoint Waypoint(EntityUid ship)
        {
            var waypoints = entMan.GetComponent<WGWaypointsComponent>(ship).Waypoints;
            Assert.That(waypoints, Has.Count.EqualTo(1), "A ship should hold one waypoint for the contract.");
            return waypoints[0];
        }
    }
}

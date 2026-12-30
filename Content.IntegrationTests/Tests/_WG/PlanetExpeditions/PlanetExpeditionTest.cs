#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server.Administration.Systems;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetExpeditions;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Parallax;
using Content.Server.Salvage;
using Content.Server.Station.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Salvage;
using Content.Shared.Salvage.Expeditions;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PlanetExpeditions;

/// <summary>
/// An expedition console offers a world's site, claiming it holds the site's terrain, clears what was left on it and
/// arms it in place with no jump, and clearing the objectives completes the mission, lets the terrain go and marks the
/// site cleared. Clearing it gives the crew standing and a follow-up contract on the site, and a crew on a world gets
/// most of its offers there.
/// </summary>
[TestFixture]
[TestOf(typeof(SalvageSystem))]
public sealed class PlanetExpeditionTest
{
    private const int Radius = 128;
    private const string MapProto = "WGExpeditionTestMap";
    private const string ClearContractor = "WGContractorColonialDevelopment";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgPlanetPoiTable
  id: WGPoisExpeditionTest
  minCount: 1
  maxCount: 1
  spacing: 32
  edgeMargin: 56
  centreClear: 24
  footprint: 24
  difficulty: Minor
  entries:
  - dungeon: WGPoiAsclepiuResearch
    name: wg-poi-asclepiu-research

- type: gameMap
  id: {MapProto}
  minPlayers: 0
  mapName: {MapProto}
  mapPath: /Maps/Test/empty.yml
  stations:
    Station:
      mapNameTemplate: {MapProto}
      stationProto: StandardNanotrasenStation
      components:
        - type: SalvageExpeditionData
";

    [Test]
    public async Task ASiteIsOfferedArmedAndCleared()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var networks = server.System<WGPlanetNetworkSystem>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var biomes = server.System<BiomeSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var contracts = server.System<WGContractSystem>();
        var salvage = server.System<SalvageSystem>();
        var missionCrew = typeof(SalvageSystem).GetMethod("WgMissionCrew", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var leftover = EntityUid.Invalid;

        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, Radius);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 1000f);
            server.CfgMan.SetCVar(PlanetCVars.PoiTable, "WGPoisExpeditionTest");
            server.CfgMan.SetCVar(PlanetCVars.PlanetExpeditions, true);
            // The site's mobs would fight each other, and Frontier's catcher unit trips a gun debug assert when it fires.
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });

        var layers = new List<EntityUid>();
        var shipMap = EntityUid.Invalid;
        var station = EntityUid.Invalid;
        var console = EntityUid.Invalid;
        var otherWorld = EntityUid.Invalid;
        var mob = EntityUid.Invalid;
        var elsewhere = EntityCoordinates.Invalid;
        WGContractHolder holder = default;
        var testMap = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var surface = proto.Index<WGPlanetSurfacePrototype>(PlanetFixture.SurfaceProto);
            var built = networks.BuildNetwork(surface, Vector2.Zero, "Asclepiu", null);
            Assert.That(built, Is.Not.Null, "The test world failed to build.");
            layers.AddRange(entMan.GetComponent<WGPlanetNetworkComponent>(built!.Value).Layers);

            // A three-tile hull with the console, as the station the offers go to.
            shipMap = maps.CreateMap(out var shipMapId);
            var ship = maps.CreateGridEntity(shipMapId);
            for (var x = 0; x < 3; x++)
            {
                maps.SetTile(ship.Owner, ship.Comp, new Vector2i(x, 0), new Tile(tileDefs["FloorSteel"].TileId));
            }

            console = entMan.SpawnAttachedTo("ComputerSalvageExpedition", new EntityCoordinates(ship.Owner, 0.5f, 0.5f));
            station = stations.InitializeNewStation(proto.Index<GameMapPrototype>(MapProto).Stations["Station"], new[] { ship.Owner }, MapProto);

            // The contract board, and the homes of contractors with planetside surveys and recoveries for a crew of one.
            var central = ContractFlowTest.Station(server, testMap, new Vector2(0f, 0f), "Frontier");
            ContractFlowTest.Station(server, testMap, new Vector2(6000f, 0f), "AnomalousLab");
            entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));

            // The crew's hand waits at the board, away from the ship and the world.
            elsewhere = new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f);
            mob = entMan.SpawnAttachedTo("MobHuman", elsewhere);
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Expedition Hand");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
        });

        var ground = layers[0];

        try
        {
            for (var i = 0; i < 600 && !entMan.HasComponent<WGPlanetPreloadedComponent>(ground); i++)
            {
                await pair.RunTicksSync(10);
            }

            Assert.That(entMan.HasComponent<WGPlanetPreloadedComponent>(ground), Is.True, "The ground never finished preloading.");

            // Offers are due now.
            await server.WaitPost(() => entMan.GetComponent<SalvageExpeditionDataComponent>(station).NextOffer = TimeSpan.Zero);
            await pair.RunTicksSync(5);

            SalvageMissionParams offer = default!;
            WGPlanetPoiSite site = default!;

            await server.WaitPost(() =>
            {
                var data = entMan.GetComponent<SalvageExpeditionDataComponent>(station);
                site = entMan.GetComponent<WGPlanetPoiComponent>(ground).Sites.Single();

                Assert.Multiple(() =>
                {
                    Assert.That(data.Missions, Has.Count.EqualTo(1), "The one site should be the one offer.");
                    offer = data.Missions.Values.Single();
                    Assert.That(offer.WgSite, Is.EqualTo("wg-poi-asclepiu-research"));
                    Assert.That(offer.WgWorld, Is.EqualTo(entMan.GetComponent<MetaDataComponent>(ground).EntityName));
                    Assert.That(offer.Difficulty, Is.EqualTo(Content.Shared.Salvage.DifficultyRating.Minor), "The table's difficulty was not used.");
                    Assert.That(site.Expeditions, Is.True);
                });

                // Nobody has been near: the site's terrain is gone, as the unloader leaves it, and an earlier job left
                // something standing on it.
                var grid = entMan.GetComponent<MapGridComponent>(ground);
                foreach (var chunk in Chunks(site.Bounds))
                {
                    biomes.WgUnloadChunk((ground, entMan.GetComponent<BiomeComponent>(ground), grid), chunk);
                }

                var middle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
                leftover = entMan.SpawnAttachedTo("MobMouse", new EntityCoordinates(ground, middle));
                site.Leftovers.Add(leftover);

                entMan.EventBus.RaiseLocalEvent(console, new ClaimSalvageMessage { Index = offer.Index });
            });

            await pair.RunTicksSync(5);

            List<EntityUid> objectives = new();
            List<Vector2i> held = new();

            await server.WaitPost(() =>
            {
                var data = entMan.GetComponent<SalvageExpeditionDataComponent>(station);
                var active = entMan.GetComponent<WGPlanetExpeditionComponent>(station).Active;

                Assert.Multiple(() =>
                {
                    Assert.That(data.ActiveMission, Is.EqualTo(offer.Index), "The claim did not take.");
                    Assert.That(data.CanFinish, Is.True);
                    Assert.That(active, Is.Not.Null, "No site mission is underway.");
                    Assert.That(site.ExpeditionClaim, Is.EqualTo(station), "The site is not marked claimed.");
                    Assert.That(entMan.GetComponent<WGPoiSignalComponent>(site.Signal).Revealed, Is.True, "The site's signal was not named.");
                    Assert.That(active!.Objectives, Is.Not.Empty, "The site got no objectives.");

                    foreach (var objective in active.Objectives)
                    {
                        var xform = entMan.GetComponent<TransformComponent>(objective);
                        Assert.That(xform.MapUid, Is.EqualTo(ground), "An objective is not on the world.");
                        var tile = xform.LocalPosition.Floored();
                        Assert.That(tile.X >= site.Bounds.Left && tile.X < site.Bounds.Right && tile.Y >= site.Bounds.Bottom && tile.Y < site.Bounds.Top,
                            Is.True, "An objective is outside the site.");
                    }

                    // The claim laid the site's terrain again and holds it for the mission.
                    var biome = entMan.GetComponent<BiomeComponent>(ground);
                    Assert.That(active.HeldChunks, Is.SupersetOf(Chunks(site.Bounds)), "The claim did not hold the site's chunks.");
                    foreach (var chunk in active.HeldChunks)
                    {
                        Assert.That(biome.LoadedChunks, Does.Contain(chunk), "A chunk under the site was not loaded.");
                        Assert.That(biomes.WgIsHeld(ground, chunk), Is.True, "A chunk under the site is not held.");
                    }

                    Assert.That(site.Leftovers, Is.Empty, "The claim kept the site's leftovers.");
                    Assert.That(entMan.Deleted(leftover) || entMan.IsQueuedForDeletion(leftover), Is.True,
                        "The claim stacked on what an earlier job left.");
                });

                objectives.AddRange(active!.Objectives);
                held.AddRange(active.HeldChunks);
            });

            // No jump: the hull is still where it was.
            Assert.That(entMan.GetComponent<TransformComponent>(console).MapUid, Is.EqualTo(shipMap), "The claim moved the hull.");

            // The clock waits for the crew: nobody is at the site yet.
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await server.WaitPost(() =>
            {
                var active = entMan.GetComponent<WGPlanetExpeditionComponent>(station).Active!;
                Assert.That(active.Arrived, Is.False, "The clock started before anyone reached the site.");
            });

            // The ship sets down at the site. (Attaching the pair's player there instead races the client's game
            // state on so big a world.)
            await server.WaitPost(() =>
            {
                var middle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
                var hull = entMan.GetComponent<TransformComponent>(console).GridUid!.Value;
                server.System<SharedTransformSystem>().SetCoordinates(hull, new EntityCoordinates(ground, middle));
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await server.WaitPost(() =>
            {
                var active = entMan.GetComponent<WGPlanetExpeditionComponent>(station).Active!;
                Assert.That(active.Arrived, Is.True, "The ship setting down at the site did not start the clock.");
                Assert.That(active.EndTime - server.Timing.CurTime, Is.GreaterThan(active.Mission.Duration - TimeSpan.FromSeconds(5)),
                    "The clock did not start from the arrival.");
            });

            // The ship lifts off again with the hand aboard; once reached, the clock no longer needs anyone at the site.
            var siteIndex = 0;
            var standing = 0;
            await server.WaitPost(() =>
            {
                siteIndex = entMan.GetComponent<WGPlanetPoiComponent>(ground).Sites.IndexOf(site);
                var hull = entMan.GetComponent<TransformComponent>(console).GridUid!.Value;
                xforms.SetCoordinates(hull, new EntityCoordinates(shipMap, Vector2.Zero));
                xforms.SetCoordinates(mob, new EntityCoordinates(hull, 2.5f, 0.5f));
                server.System<RejuvenateSystem>().PerformRejuvenate(mob);
                standing = contracts.Standing(holder, ClearContractor);
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                var crew = (List<WGContractHolder>) missionCrew.Invoke(salvage, new object[] { station, ground, siteIndex })!;
                Assert.That(crew, Does.Contain(holder), "A hand aboard the station's ship is not its crew.");

                foreach (var objective in objectives)
                    entMan.DeleteEntity(objective);
            });

            await pair.RunTicksSync(pair.SecondsToTicks(2.5f));

            await server.WaitPost(() =>
            {
                var data = entMan.GetComponent<SalvageExpeditionDataComponent>(station);
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<WGPlanetExpeditionComponent>(station).Active, Is.Null, "The mission did not end.");
                    Assert.That(data.ActiveMission, Is.Zero);
                    Assert.That(data.Cooldown, Is.True);
                    Assert.That(data.CanFinish, Is.False);
                    Assert.That(site.Cleared, Is.True, "The site is not marked cleared.");
                    Assert.That(site.ExpeditionClaim, Is.Null);
                    Assert.That(held.Where(chunk => biomes.WgIsHeld(ground, chunk)), Is.Empty, "The mission's end did not let go of its chunks.");
                    Assert.That(contracts.Standing(holder, ClearContractor) - standing, Is.EqualTo(100), "Clearing the site gave the crew aboard no standing.");
                });

                // Every clear off Carcinoma posts work on the site for the crew that cleared it. Story chapters are kept
                // for the player too, and test stories load into every test, so they are left out.
                var followUp = contracts.All.SingleOrDefault(c => c.ReservedFor == holder.User && c.Story == null
                                                                  && c.Status == WGContractStatus.Offered);
                Assert.That(followUp, Is.Not.Null, "Clearing the site posted no follow-up for its crew.");
                Assert.Multiple(() =>
                {
                    Assert.That(followUp!.PlanetGround, Is.EqualTo(ground), "The follow-up is on another world.");
                    Assert.That(followUp.PreferredSite, Is.EqualTo(siteIndex), "The follow-up is not on the cleared site.");
                    Assert.That(site.ContractClaim, Is.EqualTo(followUp.Home), "The cleared site is not held for the follow-up.");
                    Assert.That(proto.Index(followUp.Prototype).Objective,
                        Is.InstanceOf<WGContractSurvey>().Or.InstanceOf<WGContractRecovery>().Or.InstanceOf<WGContractConstruct>(),
                        "The follow-up is not a survey, recovery or construction.");
                });

                // A cleared site is not offered again.
                data.NextOffer = TimeSpan.Zero;
            });

            await pair.RunTicksSync(5);

            await server.WaitPost(() =>
            {
                var data = entMan.GetComponent<SalvageExpeditionDataComponent>(station);
                Assert.Multiple(() =>
                {
                    Assert.That(data.Missions, Is.Empty, "With the one site cleared, the console should offer nothing, not a generated map.");
                    Assert.That(data.NextOffer - server.Timing.CurTime, Is.InRange(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(3)),
                        "The console should look for a free site again in a few minutes.");
                });
            });

            // A player on foot near the site is crew; one off the ship and away from the site is not.
            var siteMiddle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
            await server.WaitPost(() => xforms.SetCoordinates(mob, new EntityCoordinates(ground, siteMiddle + new Vector2(0f, 30f))));
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                var crew = (List<WGContractHolder>) missionCrew.Invoke(salvage, new object[] { station, ground, siteIndex })!;
                Assert.That(crew, Does.Contain(holder), "A hand on foot near the site is not its crew.");
                xforms.SetCoordinates(mob, elsewhere);
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                var crew = (List<WGContractHolder>) missionCrew.Invoke(salvage, new object[] { station, ground, siteIndex })!;
                Assert.That(crew, Does.Not.Contain(holder), "A player off the ship and away from the site was counted as its crew.");
            });

            // The ship sets down on the world again, which has three free sites, while another world has eight: three of
            // the five offers are on the ship's world.
            var added = 0;
            await server.WaitPost(() =>
            {
                var hull = entMan.GetComponent<TransformComponent>(console).GridUid!.Value;
                xforms.SetCoordinates(hull, new EntityCoordinates(ground, siteMiddle));

                var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
                for (var i = 0; i < 3; i++)
                {
                    record.Sites.Add(new WGPlanetPoiSite { Name = site.Name, Bounds = site.Bounds, Difficulty = DifficultyRating.Minor });
                    added++;
                }

                otherWorld = entMan.Spawn(null, MapCoordinates.Nullspace);
                var other = entMan.AddComponent<WGPlanetPoiComponent>(otherWorld);
                other.NetworkReady = true;
                for (var i = 0; i < 8; i++)
                {
                    other.Sites.Add(new WGPlanetPoiSite { Name = site.Name, Difficulty = DifficultyRating.Minor });
                }

                entMan.GetComponent<SalvageExpeditionDataComponent>(station).NextOffer = TimeSpan.Zero;
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() =>
            {
                var offers = entMan.GetComponent<WGPlanetExpeditionComponent>(station).Offers;
                Assert.Multiple(() =>
                {
                    Assert.That(offers, Has.Count.EqualTo(5), "The console did not fill its offers.");
                    Assert.That(offers.Values.Count(o => o.Ground == ground), Is.EqualTo(3), "The ship's world did not get three of the offers.");
                });

                var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
                record.Sites.RemoveRange(record.Sites.Count - added, added);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                if (entMan.EntityExists(station))
                    stations.DeleteStation(station);
                if (entMan.EntityExists(shipMap))
                    entMan.DeleteEntity(shipMap);
                if (entMan.EntityExists(otherWorld))
                    entMan.DeleteEntity(otherWorld);
            });
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The origins of the biome chunks an area touches, as <c>BiomeSystem.WgHoldArea</c> takes them.</summary>
    private static List<Vector2i> Chunks(Box2i area)
    {
        // SharedBiomeSystem.ChunkSize, which is protected.
        const int size = 8;
        var chunks = new List<Vector2i>();
        var low = SharedMapSystem.GetChunkIndices(area.BottomLeft, size);
        var high = SharedMapSystem.GetChunkIndices(area.TopRight - Vector2i.One, size);
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
        {
            chunks.Add(new Vector2i(x, y) * size);
        }

        return chunks;
    }
}

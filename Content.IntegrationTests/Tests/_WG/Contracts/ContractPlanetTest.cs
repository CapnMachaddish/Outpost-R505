#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server.Cargo.Systems;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared.CCVar;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Server.Storage.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Physics;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// Planetside contracts on a real world: a site is claimed and armed with the world's wildlife, cleared and released,
/// what a watched release leaves goes at the next claim, bosses only guard tier 4 sites, kits unfold on it, a chain's
/// next link keeps the same site, and Carcinoma never gets a contract.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractPlanetTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: wgPlanetPoiTable
  id: WGPoisContractTest
  minCount: 1
  maxCount: 1
  spacing: 32
  edgeMargin: 56
  centreClear: 24
  footprint: 24
  entries:
  - dungeon: WGPoiAsclepiuResearch
    name: wg-poi-asclepiu-research

# Merak's two contract sites, laid out as Merak lays them: with roads, so a site's bounds are its reservation.
- type: wgPlanetPoiTable
  id: WGPoisContractMerakTest
  minCount: 2
  maxCount: 2
  spacing: 32
  edgeMargin: 56
  centreClear: 24
  footprint: 24
  roads:
    tile: RMCPlanetHybrisaAsphalt
    width: 5
  entries:
  - dungeon: WGPoiMerakMineshaft
    name: wg-poi-merak-mineshaft
    minCount: 1
    maxCount: 1
  - dungeon: WGPoiMerakOutpost
    name: wg-poi-merak-outpost
    minCount: 1
    maxCount: 1
";

    /// <summary>
    /// ASF's field data on Merak (report #1993): each Merak site a contract can use gets its terminal inside the site,
    /// and the crew's app and waypoint point at the terminal, not the middle of the site.
    /// </summary>
    [Test]
    public async Task FieldDataTerminalsOnMerak()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var networks = server.System<WGPlanetNetworkSystem>();
        var contracts = entMan.System<WGContractSystem>();
        var markerPosition = typeof(WGContractSystem).GetMethod("MarkerPosition", BindingFlags.NonPublic | BindingFlags.Instance)!;

        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, 160);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 1000f);
            server.CfgMan.SetCVar(PlanetCVars.PoiTable, "WGPoisContractMerakTest");
            server.CfgMan.SetCVar(PlanetCVars.PlanetExpeditions, false);
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });

        var map = await pair.CreateTestMap();
        var layers = new List<EntityUid>();
        EntityUid board = default, mob = default;
        WGContractHolder holder = default;

        await server.WaitPost(() =>
        {
            var built = networks.BuildNetwork(proto.Index<WGPlanetSurfacePrototype>("WGSurfaceMerak"), new Vector2(20000f, 0f), "Merak", null);
            Assert.That(built, Is.Not.Null, "The test world failed to build.");
            layers.AddRange(entMan.GetComponent<WGPlanetNetworkComponent>(built!.Value).Layers);

            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            ContractFlowTest.Station(server, map, new Vector2(6000f, 0f), "WGAsfLantern");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Surveyor");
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
            await server.WaitAssertion(() =>
            {
                var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
                Assert.That(record.Sites.Count(s => s.Expeditions), Is.EqualTo(2), "Merak's two contract sites were not placed.");

                // Two at once, so each takes the other site.
                var taken = new List<WGContract>();
                for (var i = 0; i < 2; i++)
                {
                    taken.Add(Take(contracts, mob, board, "WGContractAsfPlanetFieldData", crewCheck: false));
                }

                Assert.That(taken.Select(c => c.PlanetSite).Distinct().Count(), Is.EqualTo(2), "Both contracts took the same site.");
                foreach (var data in taken)
                {
                    var site = record.Sites[data.PlanetSite!.Value];
                    var terminal = data.Targets.Single();
                    Assert.That(InSite(entMan, terminal, ground, site), Is.True, $"{site.Dungeon}'s terminal is outside the site.");
                    Assert.That(ReachableFromEdge(entMan, ground, site, Tile(entMan, terminal)), Is.True,
                        $"{site.Dungeon}'s terminal can't be walked to from the site's edge.");

                    var at = entMan.System<SharedTransformSystem>().GetMapCoordinates(terminal);
                    var marker = (MapCoordinates?) markerPosition.Invoke(contracts, new object[] { data });
                    Assert.That(marker, Is.EqualTo(at), $"{site.Dungeon}'s waypoint does not point at its terminal.");
                    Assert.That(contracts.View(data).Coordinates, Is.EqualTo(at.Position), $"{site.Dungeon}'s app does not point at its terminal.");
                }
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CavernClearClaimsAChamber()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var networks = server.System<WGPlanetNetworkSystem>();
        var contracts = entMan.System<WGContractSystem>();
        var biomes = entMan.System<Content.Server.Parallax.BiomeSystem>();
        var mouths = entMan.System<Content.Server._WG.Caverns.WGCavernMouthSystem>();

        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, 128);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 1000f);
            server.CfgMan.SetCVar(PlanetCVars.PoiTable, "WGPoisContractTest");
            server.CfgMan.SetCVar(PlanetCVars.PlanetExpeditions, false);
            server.CfgMan.SetCVar(CavernCVars.Caverns, true);
            // Only the gate; the chamber is found from it.
            server.CfgMan.SetCVar(CavernCVars.CavernClaims, false);
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });

        var map = await pair.CreateTestMap();
        var layers = new List<EntityUid>();
        var lower = new List<EntityUid>();
        EntityUid board = default, mob = default;

        await server.WaitPost(() =>
        {
            var built = networks.BuildNetwork(proto.Index<WGPlanetSurfacePrototype>(PlanetFixture.SurfaceProto), new Vector2(20000f, 0f), "Asclepiu", null);
            Assert.That(built, Is.Not.Null, "The test world failed to build.");
            var network = entMan.GetComponent<WGPlanetNetworkComponent>(built!.Value);
            layers.AddRange(network.Layers);
            lower.AddRange(network.LowerLayers);

            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            ContractFlowTest.Station(server, map, new Vector2(6000f, 0f), "AnomalousLab");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Caver");
            minds.TransferTo(mind.Owner, mob);
        });

        var ground = layers[0];
        try
        {
            for (var i = 0; i < 600 && !entMan.HasComponent<WGPlanetPreloadedComponent>(ground); i++)
            {
                await pair.RunTicksSync(10);
            }

            Assert.That(entMan.HasComponent<WGPlanetPreloadedComponent>(ground), Is.True, "The ground never finished preloading.");
            WGContract nests = default!;
            EntityUid cavern = default;
            var held = new List<Vector2i>();
            await server.WaitAssertion(() =>
            {
                var link = entMan.GetComponent<Content.Server._WG.Caverns.WGCavernGroundComponent>(ground);
                cavern = link.Cavern;
                Assert.That(lower, Does.Contain(cavern));
                var gate = mouths.GetGate((ground, link));
                Assert.That(gate, Is.Not.Null, "The world has no cavern gate.");

                nests = Take(contracts, mob, board, "WGContractMarshalsCavernNests", crewCheck: false);
                Assert.That(nests.CavernGrid, Is.EqualTo(cavern), "The cavern clear did not claim a chamber in the cavern.");
                Assert.That(nests.PlanetSite, Is.Null, "The cavern clear claimed a surface site too.");
                Assert.That(contracts.View(nests).Briefing, Does.Contain("The site is underground."));
                var bounds = nests.SiteBounds!.Value;
                var middle = (bounds.BottomLeft + bounds.TopRight) / 2;
                Assert.That((middle - gate!.Origin).Length, Is.LessThanOrEqualTo(32f), "The chamber is not a short walk from the gate.");
                Assert.That(nests.Targets, Has.Count.InRange(2, 3));
                foreach (var nest in nests.Targets.Concat(nests.Spawned))
                {
                    var xform = entMan.GetComponent<TransformComponent>(nest);
                    Assert.That(xform.MapUid, Is.EqualTo(cavern), "Something was placed above ground.");
                    Assert.That(bounds.Contains(Tile(entMan, nest)), Is.True, "Something was placed outside the chamber.");
                }

                held.AddRange(nests.HeldChunks);
                Assert.That(held, Is.Not.Empty);
                Assert.That(held.All(chunk => biomes.WgIsHeld(cavern, chunk)), Is.True, "The chamber's rock is not held.");
                foreach (var nest in nests.Targets)
                {
                    entMan.QueueDeleteEntity(nest);
                }
            });
            await pair.RunTicksSync(150);
            await server.WaitAssertion(() =>
            {
                Assert.That(nests.Status, Is.EqualTo(WGContractStatus.Completed), "Collapsing every nest did not complete it.");
                Assert.That(nests.CavernGrid, Is.Null, "The chamber was not given back.");
                Assert.That(held.Any(chunk => biomes.WgIsHeld(cavern, chunk)), Is.False, "The chamber's rock is still held.");
            });

            // Deep survey: once the surface survey completes, its core link is posted for the same crew on the same
            // world, holding no surface site, and taken it claims a chamber in that world's cavern.
            await server.WaitAssertion(() =>
            {
                var survey = Take(contracts, mob, board, "WGContractDeepSurvey", crewCheck: false);
                Assert.That(survey.PlanetGround, Is.EqualTo(ground));
                Assert.That(survey.PlanetSite, Is.Not.Null, "The survey claimed no surface site.");
                Assert.That(contracts.View(survey).Briefing, Does.Contain("The site is on the surface."));
                var surveySite = survey.PlanetSite!.Value;
                Complete.Invoke(contracts, new object[] { survey });

                var core = contracts.All.Single(c => c.Prototype == "WGContractDeepSurveyCore" && c.Status == WGContractStatus.Offered);
                Assert.That(core.ReservedFor, Is.EqualTo(pair.Player!.UserId), "The core link was not held for the crew.");
                Assert.That(core.PlanetGround, Is.EqualTo(ground), "The core link left the survey's world.");
                Assert.That(core.PreferredSite, Is.Null, "The cavern link held a surface site.");
                Assert.That(entMan.GetComponent<WGPlanetPoiComponent>(ground).Sites[surveySite].ContractClaim, Is.Null,
                    "The survey's surface site was not given back.");

                core.Deposit = 0;
                Assert.That(contracts.ForceAccept(mob, core.Id, board), Is.True);
                Assert.That(core.CavernGrid, Is.EqualTo(cavern), "The core link did not go down into the world's cavern.");
                Assert.That(core.Beacon, Is.Null, "A cavern recovery came with an extraction beacon.");
                Assert.That(core.PlanetGround, Is.EqualTo(ground));
                Assert.That(contracts.TryAbandon(contracts.HolderOf(mob)!.Value, core.Id), Is.True);
            });
        }
        finally
        {
            // The network takes its cavern with it.
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PlanetSitesRunAndRelease()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var networks = server.System<WGPlanetNetworkSystem>();
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();
        var maps = entMan.System<SharedMapSystem>();

        await PlanetFixture.EnableFeature(pair);
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.Bounds, true);
            server.CfgMan.SetCVar(PlanetCVars.Radius, 128);
            server.CfgMan.SetCVar(PlanetCVars.Preload, true);
            server.CfgMan.SetCVar(PlanetCVars.PreloadBudget, 1000f);
            server.CfgMan.SetCVar(PlanetCVars.PoiTable, "WGPoisContractTest");
            server.CfgMan.SetCVar(PlanetCVars.PlanetExpeditions, false);
            // The site's wildlife would fight the test character's corpse-to-be; this is about placement, not combat.
            server.CfgMan.SetCVar(CCVars.NPCEnabled, false);
        });

        var map = await pair.CreateTestMap();
        var layers = new List<EntityUid>();
        EntityUid network = default, central = default, board = default, mob = default;
        WGContractHolder holder = default;

        await server.WaitPost(() =>
        {
            var built = networks.BuildNetwork(proto.Index<WGPlanetSurfacePrototype>(PlanetFixture.SurfaceProto), new Vector2(20000f, 0f), "Asclepiu", null);
            Assert.That(built, Is.Not.Null, "The test world failed to build.");
            network = built!.Value;
            layers.AddRange(entMan.GetComponent<WGPlanetNetworkComponent>(network).Layers);

            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            // Every planetside contractor's home, spread out so none crowds another.
            var homes = new[] { "AnomalousLab", "HeliosFortress", "Hokkaido", "Sevastopol", "TSFMCHalcyon", "TSFMCIndustry", "USSPCamelot", "WGAsfLantern" };
            for (var i = 0; i < homes.Length; i++)
            {
                var angle = i * System.MathF.Tau / homes.Length;
                ContractFlowTest.Station(server, map, new Vector2(System.MathF.Cos(angle), System.MathF.Sin(angle)) * 6000f, homes[i]);
            }
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Settler");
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
            Assert.That(entMan.GetComponent<WGPlanetPoiComponent>(ground).NetworkReady, Is.True, "The world's sites were never placed.");
            WGPlanetPoiSite site = default!;
            var fauna = proto.EnumeratePrototypes<WGContractWorldFaunaPrototype>().Single(f => f.World == PlanetFixture.SurfaceProto);

            // Clearing: dens and natives inside the site, the signal named; clearing completes it and gives the site back.
            WGContract dens = default!;
            await server.WaitAssertion(() =>
            {
                site = entMan.GetComponent<WGPlanetPoiComponent>(ground).Sites.Single();
                dens = Take(contracts, mob, board, "WGContractMarshalsPlanetDens");
                Assert.That(dens.PlanetWorld, Is.EqualTo(PlanetFixture.SurfaceProto));
                Assert.That(site.ContractClaim, Is.EqualTo(dens.Home), "The site was not claimed.");
                Assert.That(entMan.GetComponent<WGPoiSignalComponent>(site.Signal).Revealed, Is.True, "The site's signal was not named.");
                Assert.That(dens.Targets, Has.Count.InRange(2, 3));
                Assert.That(dens.Spawned, Has.Count.InRange(4, 6), "The site was not armed with the world's wildlife.");

                // Ecology supply takes no site: it starts on the world while its only site is held.
                var ecology = Take(contracts, mob, board, "WGContractEcologyVerda", false);
                Assert.That(ecology.PlanetGround, Is.EqualTo(ground));
                Assert.That(ecology.PlanetWorld, Is.EqualTo(PlanetFixture.SurfaceProto));
                Assert.That(ecology.PlanetSite, Is.Null, "Ecology supply claimed a site.");
                Assert.That(contracts.TryAbandon(contracts.HolderOf(mob)!.Value, ecology.Id), Is.True);

                foreach (var native in dens.Spawned)
                {
                    var id = entMan.GetComponent<MetaDataComponent>(native).EntityPrototype!.ID;
                    Assert.That(fauna.Light.Concat(fauna.Heavy).Concat(fauna.Boss).Any(m => m.Id == id), Is.True, $"{id} is not Asclepiu wildlife.");
                }

                foreach (var placed in dens.Targets.Concat(dens.Spawned))
                {
                    Assert.That(InSite(entMan, placed, ground, site), Is.True, "Something was placed outside the site.");
                }

                // Objectives stand in the site's buildings, not out in the ground round them. A generated building can
                // come out with no door to the open ground; then its focus is outside too and the dens stand beside it.
                var roofs = server.System<SharedRoofSystem>();
                var groundGrid = entMan.GetComponent<MapGridComponent>(ground);
                var roof = entMan.GetComponent<RoofComponent>(ground);
                if (dens.SiteFocus is { } focus && roofs.IsRooved((ground, groundGrid, roof), focus))
                {
                    foreach (var den in dens.Targets)
                    {
                        Assert.That(roofs.IsRooved((ground, groundGrid, roof), Tile(entMan, den)), Is.True,
                            "A den was set down outside the site's buildings.");
                    }
                }

                Assert.That(contracts.View(dens).Location, Does.Contain(entMan.GetComponent<MetaDataComponent>(ground).EntityName));
            });

            // A den with a player beside it breeds the world's common wildlife up to its cap, and no further.
            var bred = dens.Targets[0];
            var natives = 0;
            await server.WaitPost(() =>
            {
                foreach (var den in dens.Targets)
                {
                    entMan.GetComponent<WGContractDenComponent>(den).Interval = Vector2.Zero;
                }

                natives = dens.Spawned.Count;
                xforms.SetCoordinates(mob, entMan.GetComponent<TransformComponent>(bred).Coordinates.Offset(new Vector2(1f, 0f)));
            });
            await pair.RunTicksSync(600);
            await server.WaitAssertion(() =>
            {
                var breed = entMan.GetComponent<WGContractDenComponent>(bred);
                var turf = server.System<TurfSystem>();
                var den = Tile(entMan, bred);
                var beside = Enumerable.Range(0, 9).Where(i => i != 4).Select(i => den + new Vector2i(i % 3 - 1, i / 3 - 1))
                    .Where(tile => !turf.IsTileBlocked(ground, tile, CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable));
                var apart = (xforms.GetWorldPosition(mob) - xforms.GetWorldPosition(bred)).Length();
                Assert.That(breed.Brood, Has.Count.EqualTo(breed.Cap), $"The den did not breed up to its cap. Contract {dens.Status}, "
                    + $"den at {den} with clear tiles [{string.Join(" ", beside)}], next birth {breed.NextBirth}, now {server.Timing.CurTime}, "
                    + $"player {entMan.GetComponent<Content.Shared.Mobs.Components.MobStateComponent>(mob).CurrentState} {apart:0.0} m away.");
                var light = proto.EnumeratePrototypes<WGContractWorldFaunaPrototype>().Single(f => f.World == PlanetFixture.SurfaceProto).Light;
                foreach (var born in breed.Brood)
                {
                    Assert.That(light.Any(m => m.Id == entMan.GetComponent<MetaDataComponent>(born).EntityPrototype!.ID), Is.True, "The den bred something not of its world.");
                    Assert.That(dens.Spawned, Does.Contain(born), "What the den bred is not the contract's to clean up.");
                    Assert.That(entMan.HasComponent<GhostRoleComponent>(born), Is.False, "What the den bred is a ghost role.");
                }
            });
            await pair.RunTicksSync(300);
            await server.WaitAssertion(() =>
            {
                var breed = entMan.GetComponent<WGContractDenComponent>(bred);
                Assert.That(breed.Brood, Has.Count.EqualTo(breed.Cap), "The den bred past its cap.");
                Assert.That(dens.Spawned.Count - natives, Is.LessThanOrEqualTo(breed.Cap * dens.Targets.Count), "Dens bred past their caps.");
                // Waiting by the den with its brood wears the character down; later steps need it standing.
                entMan.System<Content.Server.Administration.Systems.RejuvenateSystem>().PerformRejuvenate(mob);
                xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
                foreach (var den in dens.Targets)
                {
                    entMan.QueueDeleteEntity(den);
                }
            });
            await pair.RunTicksSync(150);
            await server.WaitAssertion(() =>
            {
                Assert.That(dens.Status, Is.EqualTo(WGContractStatus.Completed), "Collapsing every den did not complete it.");
                Assert.That(site.ContractClaim, Is.Null, "The site was not given back.");
                Assert.That(dens.Spawned, Is.Empty);
            });

            // Taken while standing on the world: a player there loads the ground round them.
            await server.WaitPost(() =>
            {
                var middle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
                xforms.SetCoordinates(mob, new EntityCoordinates(ground, middle + new Vector2(0f, 40f)));
            });
            await pair.RunTicksSync(60);
            // Given back with someone there to see it, what stood on the site stays as its leftovers.
            var left = new List<EntityUid>();
            await server.WaitAssertion(() =>
            {
                var onWorld = Take(contracts, mob, board, "WGContractMarshalsPlanetDens");
                Assert.That(onWorld.PlanetSite, Is.EqualTo(0), "A contract taken on its world did not claim the site.");
                left.AddRange(onWorld.Spawned.Concat(onWorld.Targets));
                Assert.That(contracts.TryAbandon(holder, onWorld.Id), Is.True);
                Assert.That(left.All(uid => !entMan.IsQueuedForDeletion(uid) && !entMan.Deleted(uid)), Is.True,
                    "What stood on the site was removed in front of the player.");
                Assert.That(site.Leftovers, Is.SupersetOf(left), "What stood on the site was dropped instead of kept as leftovers.");
                xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            });
            await pair.RunTicksSync(5);

            // A field board on the world lists that world's planetside offers alone, and a planetside offer taken on the
            // world is handed out there.
            EntityUid field = default;
            await server.WaitAssertion(() =>
            {
                var middle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
                field = entMan.SpawnAttachedTo("WGContractBoardPlanetside", new EntityCoordinates(ground, middle + new Vector2(0f, 30f)));
                var here = contracts.PostOffer("WGContractMarshalsPlanetDens")!;
                var space = contracts.PostOffer("WGContractMarshalGunship");
                var listed = contracts.State(mob, WGContractBoards.Planetside, at: field).Offers.Select(o => o.Id).ToList();
                Assert.That(listed, Does.Contain(here.Id), "The field board did not list its world's planetside offer.");
                if (space != null)
                    Assert.That(listed, Does.Not.Contain(space.Id), "The field board listed work in space.");

                here.PlanetGround = central;
                listed = contracts.State(mob, WGContractBoards.Planetside, at: field).Offers.Select(o => o.Id).ToList();
                Assert.That(listed, Does.Not.Contain(here.Id), "The field board listed another world's offer.");
                here.PlanetGround = ground;

                Assert.That(contracts.BoardFor(here.Id, mob), Is.Not.EqualTo(field), "An offer taken off its world went to its world's field board.");
                xforms.SetCoordinates(mob, new EntityCoordinates(ground, middle + new Vector2(0f, 32f)));
                Assert.That(contracts.BoardFor(here.Id, mob), Is.EqualTo(field), "An offer taken on its world was not handed out at its field board.");
                xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            });

            // A planetside recovery is handed in at a cargo hub on its world. The hub is a stand-in: a second site in the
            // world's middle, marked as a hub's.
            WGContract recorder = default!;
            Vector2 hubAt = default;
            await server.WaitAssertion(() =>
            {
                recorder = Take(contracts, mob, board, "WGContractColonyPlanetRecorder", crewCheck: false);
                Assert.That(recorder.Items, Is.Not.Empty);
                var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
                // The world's middle, which the POI table keeps clear of sites.
                var origin = Vector2i.Zero;
                record.Sites.Add(new WGPlanetPoiSite
                {
                    Name = site.Name,
                    Origin = origin,
                    Bounds = new Box2i(origin - new Vector2i(6, 6), origin + new Vector2i(6, 6)),
                    Expeditions = false,
                });
                var hub = entMan.Spawn(null, MapCoordinates.Nullspace);
                var hubComp = entMan.AddComponent<Content.Server._WG.PlanetCargoHubs.WGPlanetCargoHubComponent>(hub);
                hubComp.Ground = ground;
                hubComp.Origin = origin;
                entMan.EnsureComponent<Content.Server._WG.PlanetCargoHubs.WGPlanetCargoHubsComponent>(ground).Stations.Add(hub);
                hubAt = new Vector2(origin.X + 0.5f, origin.Y + 0.5f);
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(recorder.Status, Is.EqualTo(WGContractStatus.Active), "The recorder was handed in where it lay.");
                foreach (var item in recorder.Items)
                {
                    xforms.SetCoordinates(item, new EntityCoordinates(ground, hubAt));
                }
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(recorder.Status, Is.EqualTo(WGContractStatus.Completed), "The recorder was not handed in at the hub.");
                var record = entMan.GetComponent<WGPlanetPoiComponent>(ground);
                record.Sites.RemoveAt(record.Sites.Count - 1);
                entMan.RemoveComponent<Content.Server._WG.PlanetCargoHubs.WGPlanetCargoHubsComponent>(ground);
                entMan.DeleteEntity(field);
            });
            await pair.RunTicksSync(5);

            // Construction, as a chain's first link: a kit's examine names the site and world, both kits set down on one
            // tile unfold only one, the other unfolds once moved to a clear tile, and the next link keeps the same site.
            WGContract claim = default!;
            EntityUid first = default, second = default;
            Vector2i clearA = default, clearB = default;
            var standing = new HashSet<EntityUid>();
            await server.WaitAssertion(() =>
            {
                claim = Take(contracts, mob, board, "WGContractOutpostClaim", crewCheck: false);
                Assert.That(site.Leftovers, Is.Empty, "A new claim did not clear the site's leftovers.");
                // The hub recovery above claimed the site first, so its leftovers may already be gone.
                Assert.That(left.All(uid => entMan.Deleted(uid) || entMan.IsQueuedForDeletion(uid)), Is.True,
                    "A new claim stacked on what the last one left.");
                // No other site on the world is free now, so the next link can only come from the site this one holds.
                site.Expeditions = false;
                Assert.That(claim.Items, Has.Count.EqualTo(2));
                first = claim.Items[0];
                second = claim.Items[1];

                var examine = server.System<ExamineSystemShared>().GetExamineText(first, mob).ToString();
                Assert.That(examine, Does.Contain(entMan.GetComponent<MetaDataComponent>(ground).EntityName), "The kit's examine did not name its world.");
                Assert.That(examine, Does.Contain(server.ResolveDependency<ILocalizationManager>().GetString(site.Name)), "The kit's examine did not name its site.");
                Assert.That(examine, Does.Not.Contain(server.ResolveDependency<ILocalizationManager>().GetString("wg-contract-station-unknown")), "The kit still says to deliver to a station.");

                var clear = ClearTiles(entMan, ground, site).Take(2).ToList();
                Assert.That(clear, Has.Count.EqualTo(2), "The site has no two clear tiles.");
                (clearA, clearB) = (clear[0], clear[1]);

                // The site's own buildings may hold the same machines; only what the kits unfold counts.
                var machines = entMan.EntityQueryEnumerator<MetaDataComponent>();
                while (machines.MoveNext(out var uid, out var meta))
                {
                    if (meta.EntityPrototype?.ID is "WGContractOutpostBeacon" or "Autolathe")
                        standing.Add(uid);
                }

                foreach (var kit in claim.Items)
                {
                    xforms.SetCoordinates(kit, new EntityCoordinates(ground, new Vector2(clearA.X + 0.5f, clearA.Y + 0.5f)));
                }
            });
            await pair.RunTicksSync(150);
            EntityUid waiting = default;
            await server.WaitAssertion(() =>
            {
                Assert.That(claim.Delivered, Is.EqualTo(1), "Two kits on one tile did not unfold exactly one.");
                waiting = new[] { first, second }.Single(k => !entMan.Deleted(k) && !entMan.IsQueuedForDeletion(k));
                Assert.That(entMan.GetComponent<WGContractKitComponent>(waiting).BlockedAt, Is.EqualTo(clearA), "The blocked kit's holder was not told.");
                // What it unfolds into is a priced machine, to show contract machines sell for nothing.
                entMan.GetComponent<WGContractKitComponent>(waiting).Unfold = "Autolathe";
                xforms.SetCoordinates(waiting, new EntityCoordinates(ground, new Vector2(clearB.X + 0.5f, clearB.Y + 0.5f)));
            });
            await pair.RunTicksSync(150);
            WGContract next = default!;
            await server.WaitAssertion(() =>
            {
                Assert.That(claim.Status, Is.EqualTo(WGContractStatus.Completed), "Kits set down on the site did not complete it.");
                var built = new List<EntityUid>();
                var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var meta, out var xform))
                {
                    if (meta.EntityPrototype?.ID is "WGContractOutpostBeacon" or "Autolathe" && xform.MapUid == ground && xform.Anchored
                        && !standing.Contains(uid) && site.Bounds.Contains(Tile(entMan, uid)))
                        built.Add(uid);
                }

                Assert.That(built, Has.Count.EqualTo(2), "The kits did not unfold into anchored machines on the site.");
                Assert.That(built.Select(b => Tile(entMan, b)), Is.EquivalentTo(new[] { clearA, clearB }), "A kit unfolded on a blocked tile.");
                var pricing = server.System<PricingSystem>();
                var bought = entMan.Spawn("Autolathe", new MapCoordinates(new Vector2(500f, 500f), map.MapId));
                Assert.That(pricing.GetPrice(bought), Is.GreaterThan(0), "A bought autolathe should be worth something.");
                entMan.DeleteEntity(bought);
                foreach (var machine in built)
                {
                    Assert.That(pricing.GetPrice(machine), Is.EqualTo(0), "An unfolded contract machine is worth money.");
                    Assert.That(entMan.HasComponent<NoDeconstructComponent>(machine), Is.True, "An unfolded contract machine can be taken apart.");
                }

                next = contracts.All.SingleOrDefault(c => c.Prototype == "WGContractOutpostClearance")!;
                site.Expeditions = true;
                Assert.That(next, Is.Not.Null, "The next link was not posted when no other site was free.");
                Assert.That(next.ReservedFor, Is.EqualTo(holder.User));
                Assert.That(next.PreferredSite, Is.EqualTo(0), "The next link was not given the same site.");
                Assert.That(site.ContractClaim, Is.EqualTo(next.Home), "The site was not held for the next link.");
                next.Deposit = 0;
                Assert.That(contracts.ForceAccept(mob, next.Id, board), Is.True);
                Assert.That(next.PlanetSite, Is.EqualTo(0), "The next link did not build on the same site.");
                Assert.That(contracts.TryAbandon(holder, next.Id), Is.True);
                Assert.That(site.ContractClaim, Is.Null, "Abandoning the link did not give the site back.");
            });

            // A chain's construct link comes down by drop pod beside its site, the kits inside, not at the board.
            await server.WaitAssertion(() =>
            {
                var power = contracts.PostOffer("WGContractOutpostPower")!;
                Assert.That(power, Is.Not.Null);
                power.ReservedFor = holder.User;
                power.Deposit = 0;
                Assert.That(contracts.ForceAccept(mob, power.Id, board), Is.True);
                var pods = new List<EntityUid>();
                var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out var meta, out var xform))
                {
                    if (meta.EntityPrototype?.ID == "WGContractDropPod")
                        pods.Add(uid);
                }

                Assert.That(pods, Has.Count.EqualTo(1), "The chain link's kits did not come down by drop pod.");
                Assert.That(entMan.GetComponent<TransformComponent>(pods[0]).MapUid, Is.EqualTo(power.PlanetGround), "The pod landed off the site's world.");
                var bounds = power.SiteBounds!.Value;
                var centre = (bounds.BottomLeft + bounds.TopRight) / 2;
                Assert.That((Tile(entMan, pods[0]) - centre).Length,
                    Is.InRange((float) WGContractSystem.DropPodMinRange, (float) WGContractSystem.DropPodMaxRange), "The pod landed out of range of the site.");
                var storage = entMan.GetComponent<EntityStorageComponent>(pods[0]);
                Assert.That(power.Items, Is.Not.Empty);
                Assert.That(power.Items.All(kit => storage.Contents.Contains(kit)), Is.True, "The kits are not inside the pod.");
                Assert.That(contracts.TryAbandon(holder, power.Id), Is.True);
            });

            // A planetside recovery comes with an extraction beacon: used by the find, it completes the job at 85% of its pay.
            await server.WaitAssertion(() =>
            {
                var lift = Take(contracts, mob, board, "WGContractColonyPlanetRecorder", crewCheck: false);
                Assert.That(lift.Items, Is.Not.Empty);
                Entity<WGContractBeaconComponent>? beacon = null;
                var query = entMan.EntityQueryEnumerator<WGContractBeaconComponent>();
                while (query.MoveNext(out var uid, out var comp))
                {
                    if (comp.Contract == lift.Id)
                        beacon = (uid, comp);
                }

                Assert.That(beacon, Is.Not.Null, "The recovery came with no extraction beacon.");
                Assert.That(entMan.System<SharedHandsSystem>().IsHolding(mob, beacon!.Value.Owner), Is.True,
                    "The beacon was not put in the taker's hand.");
                var at = entMan.GetComponent<TransformComponent>(lift.Items[0]).Coordinates;
                // Off the world's surface, it sends nothing up.
                Assert.That(contracts.TryExtract(beacon.Value, mob), Is.False, "The beacon sent up a find from off its world.");
                entMan.System<SharedContainerSystem>().TryRemoveFromContainer(beacon.Value.Owner, true);
                foreach (var item in lift.Items)
                {
                    xforms.SetCoordinates(item, at);
                }

                xforms.SetCoordinates(beacon.Value, at);
                var owed = contracts.Owed(holder);
                var template = server.ResolveDependency<IPrototypeManager>().Index<WGContractPrototype>(lift.Prototype);
                // Its bonus objectives are all met here: nobody died, and it is done well inside the time.
                var bonus = template.Bonuses.Sum(b => b.Pay);
                var expected = WGContractSystem.CrewPool((int) System.Math.Round(lift.Reward * WGContractSystem.ExtractionPay * (1f + bonus)),
                    template, 1);
                Assert.That(contracts.TryExtract(beacon.Value, mob), Is.True, "The beacon did not send the find up.");
                Assert.That(lift.Status, Is.EqualTo(WGContractStatus.Completed), "Extracting the find did not complete the recovery.");
                // A newcomer's first finished contract this shift pays more, if this is it.
                Assert.That(contracts.Owed(holder) - owed, Is.EqualTo(expected).Or.EqualTo(expected + (int) System.MathF.Round(expected * server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay)),
                    "The extraction did not pay 85% of the fee, with its bonuses.");
            });
            await pair.RunTicksSync(5);

            // The chain's commission is handed in at its outpost: not at the board's station, but beside a built beacon.
            WGContract commission = default!;
            await server.WaitAssertion(() =>
            {
                commission = contracts.PostOffer("WGContractOutpostCommission")!;
                Assert.That(commission, Is.Not.Null);
                commission.TurnInGround = ground;
                Assert.That(contracts.View(commission).Map?.World, Is.Not.Null, "The commission is not drawn at its outpost's world (report 2463).");
                // An empty manifest, so the test is about where it is handed in, not what is packed.
                commission.Goods.Clear();
                Assert.That(contracts.ForceAccept(mob, commission.Id, board), Is.True);
                Assert.That(commission.Items, Is.Not.Empty);
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(commission.Status, Is.EqualTo(WGContractStatus.Active), "The commission was handed in at the board's station.");
                EntityUid? beacon = null;
                var query = entMan.EntityQueryEnumerator<WGContractTurnInPadComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out _, out var xform))
                {
                    if (xform.MapUid == ground)
                        beacon = uid;
                }

                Assert.That(beacon, Is.Not.Null, "No built outpost stands on the site.");
                xforms.SetCoordinates(commission.Items[0], entMan.GetComponent<TransformComponent>(beacon!.Value).Coordinates.Offset(new Vector2(1f, 0f)));
            });
            await pair.RunTicksSync(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(commission.Status, Is.EqualTo(WGContractStatus.Completed), "The commission was not handed in at its outpost.");
            });

            // Every planetside template in the game starts on the site with its objective inside it, and gives the site back.
            // Road sweeps, cavern contracts and ecology supply claim no surface site; their own tests cover them. Only
            // this fixture's world is built, so a template kept to other worlds can't post here.
            await server.WaitAssertion(() =>
            {
                var planetside = proto.EnumeratePrototypes<WGContractPrototype>()
                    .Where(p => p.Objective.Planet is { Cavern: false } planet
                                && (planet.Worlds.Count == 0 || planet.Worlds.Contains(PlanetFixture.SurfaceProto))
                                && p.Objective is not (WGContractSweep or WGContractSupply)).ToList();
                Assert.That(planetside, Has.Count.GreaterThan(10));
                foreach (var template in planetside)
                {
                    var contract = Take(contracts, mob, board, template.ID, crewCheck: false);
                    Assert.That(contract.PlanetSite, Is.EqualTo(0), $"{template.ID} did not claim the site.");
                    // One boss guards a tier 4 site, unless it is only somewhere to set kits down.
                    var bossed = template.Tier >= 4 && template.Objective is not WGContractConstruct;
                    Assert.That(Bosses(entMan, fauna, contract.Spawned), Is.EqualTo(bossed ? 1 : 0),
                        $"{template.ID} spawned the wrong number of bosses.");
                    Assert.That(site.ContractClaim, Is.EqualTo(contract.Home), $"{template.ID} did not mark the site claimed.");
                    var placed = contract.Targets.Concat(contract.Anomalies).Concat(contract.Spawned).ToList();
                    if (template.Objective is WGContractRecovery)
                        placed.AddRange(contract.Items);
                    Assert.That(placed, Is.Not.Empty, $"{template.ID} put nothing on the site.");
                    foreach (var uid in placed)
                    {
                        Assert.That(InSite(entMan, uid, ground, site), Is.True, $"{template.ID} placed something outside the site.");
                    }

                    if (template.Objective is WGContractConstruct construct)
                    {
                        Assert.That(contract.Items, Has.Count.EqualTo(contract.Count), $"{template.ID} handed out the wrong number of kits.");
                        foreach (var kit in construct.Kits)
                        {
                            var handed = contract.Items.Count(i => entMan.GetComponent<MetaDataComponent>(i).EntityPrototype!.ID == kit.Entity.Id);
                            Assert.That(handed, Is.InRange(kit.Count.X, kit.Count.Y), $"{template.ID} handed out {handed} of {kit.Entity}.");
                        }
                    }

                    Assert.That(contracts.TryAbandon(holder, contract.Id), Is.True);
                    Assert.That(site.ContractClaim, Is.Null, $"{template.ID} kept the site after it was abandoned.");
                }
            });

            // A planetside download: standing by the terminal runs it and brings the world's wildlife in waves.
            WGContract archive = default!;
            var before = 0;
            await server.WaitAssertion(() =>
            {
                archive = Take(contracts, mob, board, "WGContractSevPlanetArchive", crewCheck: false);
                before = archive.Spawned.Count;
                // The sites' guards maul whoever stands at the terminal, and a downed crew runs no download.
                entMan.System<Content.Server.Administration.Systems.RejuvenateSystem>().PerformRejuvenate(mob);
                entMan.System<SharedGodmodeSystem>().EnableGodmode(mob);
                Assert.That(contracts.View(archive).Coordinates,
                    Is.EqualTo(entMan.System<SharedTransformSystem>().GetMapCoordinates(archive.Targets[0]).Position),
                    "The archive's app does not point at its terminal.");
                xforms.SetCoordinates(mob, entMan.GetComponent<TransformComponent>(archive.Targets[0]).Coordinates.Offset(new Vector2(1f, 0f)));
            });
            await pair.RunTicksSync(150);
            await server.WaitAssertion(() =>
            {
                Assert.That(archive.Started && archive.Progress > System.TimeSpan.Zero, Is.True, "Standing by the terminal did not run the download.");
                Assert.That(archive.Spawned.Count, Is.GreaterThan(before), "No wave of the world's wildlife came.");
                foreach (var native in archive.Spawned)
                {
                    Assert.That(InSite(entMan, native, ground, site), Is.True, "A wave landed outside the site.");
                }

                // Waves come from close by, where the crew at the terminal sees them.
                var terminal = Tile(entMan, archive.Targets[0]);
                foreach (var native in archive.Spawned.Skip(before))
                {
                    Assert.That((Tile(entMan, native) - terminal).Length, Is.LessThanOrEqualTo(17f),
                        "A wave landed out of sight of the terminal.");
                }

                Assert.That(contracts.TryAbandon(holder, archive.Id), Is.True);
                xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            });

            // A tier 4 download: its waves bring no bosses; the one that guards the site came with the claim.
            WGContract hold = default!;
            await server.WaitAssertion(() =>
            {
                hold = Take(contracts, mob, board, "WGContractOutpostHold", crewCheck: false);
                before = hold.Spawned.Count;
                Assert.That(Bosses(entMan, fauna, hold.Spawned), Is.EqualTo(1), "The tier 4 site was not guarded by one boss.");
                xforms.SetCoordinates(mob, entMan.GetComponent<TransformComponent>(hold.Targets[0]).Coordinates.Offset(new Vector2(1f, 0f)));
            });
            for (var wave = 0; wave < 3; wave++)
            {
                await server.WaitPost(() => hold.NextWave = System.TimeSpan.Zero);
                await pair.RunTicksSync(40);
            }

            await server.WaitAssertion(() =>
            {
                Assert.That(hold.Spawned.Count, Is.GreaterThan(before + 2), "The download's waves did not come.");
                Assert.That(Bosses(entMan, fauna, hold.Spawned), Is.EqualTo(1), "A download wave brought another boss.");
                Assert.That(contracts.TryAbandon(holder, hold.Id), Is.True);
                entMan.System<SharedGodmodeSystem>().DisableGodmode(mob);
                xforms.SetCoordinates(mob, new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            });

            // With every site taken an offer that can't start stays on the board; a site an expedition cleared is still free.
            await server.WaitAssertion(() =>
            {
                var waiting = contracts.PostOffer("WGContractMarshalsPlanetDens")!;
                Assert.That(waiting, Is.Not.Null);
                waiting.Deposit = 0;
                // The board shows how many dens before anyone takes it.
                var posted = waiting.Count;
                Assert.That(posted, Is.GreaterThan(0), "A clear offer showed no targets before it was taken.");
                site.ExpeditionClaim = central;
                try
                {
                    Assert.That(contracts.ForceAccept(mob, waiting.Id, board), Is.False, "An offer with no free site started.");
                    Assert.That(contracts.Get(waiting.Id), Is.SameAs(waiting), "An offer with no free site was taken off the board.");
                    Assert.That(waiting.Status, Is.EqualTo(WGContractStatus.Offered));
                }
                finally
                {
                    site.ExpeditionClaim = null;
                }

                site.Cleared = true;
                try
                {
                    Assert.That(contracts.ForceAccept(mob, waiting.Id, board), Is.True, "A site an expedition cleared turned the contract away.");
                    Assert.That(waiting.PlanetSite, Is.EqualTo(0));
                    Assert.That(waiting.Targets, Has.Count.EqualTo(posted), "The contract spawned a different count than its offer showed.");
                    Assert.That(contracts.TryAbandon(holder, waiting.Id), Is.True);
                }
                finally
                {
                    site.Cleared = false;
                }
            });

            // Carcinoma: the same world under Carcinoma's name gets no planetside offer at all.
            await server.WaitAssertion(() =>
            {
                var comp = entMan.GetComponent<WGPlanetNetworkComponent>(network);
                var surface = comp.Surface;
                comp.Surface = "WGSurfaceCarcinoma";
                try
                {
                    Assert.That(contracts.PostOffer("WGContractMarshalsPlanetDens"), Is.Null, "A contract was posted on Carcinoma.");
                }
                finally
                {
                    comp.Surface = surface;
                }
            });
        }
        finally
        {
            await PlanetFixture.Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    private static bool InSite(IEntityManager entMan, EntityUid uid, EntityUid ground, WGPlanetPoiSite site)
    {
        var xform = entMan.GetComponent<TransformComponent>(uid);
        if (xform.MapUid != ground)
            return false;

        var tile = new Vector2i((int) System.MathF.Floor(xform.LocalPosition.X), (int) System.MathF.Floor(xform.LocalPosition.Y));
        return site.Bounds.Contains(tile);
    }

    /// <summary>Whether a walk over open floor and doors from the site's edge comes next to a tile.</summary>
    private static bool ReachableFromEdge(IEntityManager entMan, EntityUid ground,
        WGPlanetPoiSite site, Vector2i target)
    {
        var maps = entMan.System<SharedMapSystem>();
        var turfs = entMan.System<TurfSystem>();
        var grid = entMan.GetComponent<MapGridComponent>(ground);
        var bounds = site.Bounds;

        bool Open(Vector2i tile)
        {
            if (!maps.TryGetTileRef(ground, grid, tile, out var tileRef) || turfs.IsSpace(tileRef))
                return false;

            if (!turfs.IsTileBlocked(ground, tile, CollisionGroup.Impassable, grid))
                return true;

            var anchored = maps.GetAnchoredEntities(ground, grid, tile);
            while (anchored.MoveNext(out var uid))
            {
                if (entMan.HasComponent<DoorComponent>(uid))
                    return true;
            }

            return false;
        }

        var seen = new HashSet<Vector2i>();
        var queue = new Queue<Vector2i>();
        for (var x = bounds.Left; x <= bounds.Right; x++)
        for (var y = bounds.Bottom; y <= bounds.Top; y++)
        {
            var tile = new Vector2i(x, y);
            if ((x == bounds.Left || y == bounds.Bottom || x == bounds.Right || y == bounds.Top) && Open(tile) && seen.Add(tile))
                queue.Enqueue(tile);
        }

        var steps = new[] { new Vector2i(1, 0), new Vector2i(-1, 0), new Vector2i(0, 1), new Vector2i(0, -1) };
        while (queue.TryDequeue(out var tile))
        {
            if ((tile - target).Length <= 1f)
                return true;

            foreach (var step in steps)
            {
                var next = tile + step;
                if (bounds.Contains(next) && !seen.Contains(next) && Open(next))
                {
                    seen.Add(next);
                    queue.Enqueue(next);
                }
            }
        }

        return false;
    }

    private static int Bosses(IEntityManager entMan, WGContractWorldFaunaPrototype fauna, List<EntityUid> spawned)
    {
        return spawned.Count(uid => !entMan.Deleted(uid)
                                    && fauna.Boss.Any(b => b.Id == entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID));
    }

    private static Vector2i Tile(IEntityManager entMan, EntityUid uid)
    {
        var position = entMan.GetComponent<TransformComponent>(uid).LocalPosition;
        return new Vector2i((int) System.MathF.Floor(position.X), (int) System.MathF.Floor(position.Y));
    }

    /// <summary>The site's floor tiles with nothing solid on them, as cargo or a kit needs.</summary>
    private static IEnumerable<Vector2i> ClearTiles(IEntityManager entMan, EntityUid ground, WGPlanetPoiSite site)
    {
        var maps = entMan.System<SharedMapSystem>();
        var turf = entMan.System<TurfSystem>();
        var grid = entMan.GetComponent<MapGridComponent>(ground);
        const CollisionGroup blockers = CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable;
        for (var x = site.Bounds.Left; x < site.Bounds.Right; x++)
        {
            for (var y = site.Bounds.Bottom; y < site.Bounds.Top; y++)
            {
                var index = new Vector2i(x, y);
                if (maps.TryGetTileRef(ground, grid, index, out var tile) && !turf.IsSpace(tile)
                    && !turf.IsTileBlocked(ground, index, blockers, grid))
                    yield return index;
            }
        }
    }

    /// <summary>Completes a live contract at once, as its objective being met would.</summary>
    internal static readonly MethodInfo Complete = typeof(WGContractSystem).GetMethod("Complete", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static WGContract Take(WGContractSystem contracts, EntityUid mob, EntityUid board, string id, bool crewCheck = true)
    {
        var offer = contracts.PostOffer(id)!;
        Assert.That(offer, Is.Not.Null, $"{id} could not be posted.");
        offer.Deposit = 0;
        if (!crewCheck)
        {
            Assert.That(contracts.ForceAccept(mob, offer.Id, board), Is.True, $"{id} did not start.");
            return offer;
        }

        Assert.That(contracts.TryAccept(mob, offer.Id, board), Is.Null, $"{id} was not accepted.");
        return offer;
    }
}

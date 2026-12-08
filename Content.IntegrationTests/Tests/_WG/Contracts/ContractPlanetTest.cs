#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Planets;
using Content.Shared.CCVar;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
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
";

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
            board = entMan.SpawnEntity("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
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

            // Construction, as a chain's first link: kits unfold on the site and the next link keeps the same site.
            WGContract claim = default!;
            await server.WaitAssertion(() =>
            {
                claim = Take(contracts, mob, board, "WGContractOutpostClaim", crewCheck: false);
                Assert.That(site.Leftovers, Is.Empty, "A new claim did not clear the site's leftovers.");
                Assert.That(left.All(entMan.IsQueuedForDeletion), Is.True, "A new claim stacked on what the last one left.");
                // No other site on the world is free now, so the next link can only come from the site this one holds.
                site.Expeditions = false;
                Assert.That(claim.Items, Has.Count.EqualTo(2));
                var middle = new Vector2((site.Bounds.Left + site.Bounds.Right) / 2f, (site.Bounds.Bottom + site.Bounds.Top) / 2f);
                var offset = 0f;
                foreach (var kit in claim.Items)
                {
                    xforms.SetCoordinates(kit, new EntityCoordinates(ground, middle + new Vector2(offset, 0f)));
                    offset += 2f;
                }
            });
            await pair.RunTicksSync(150);
            WGContract next = default!;
            await server.WaitAssertion(() =>
            {
                Assert.That(claim.Status, Is.EqualTo(WGContractStatus.Completed), "Kits set down on the site did not complete it.");
                var beacons = 0;
                var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (meta.EntityPrototype?.ID == "WGContractOutpostBeacon" && xform.MapUid == ground && xform.Anchored)
                        beacons++;
                }

                Assert.That(beacons, Is.EqualTo(2), "The kits did not unfold into anchored beacons on the site.");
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

            // Every planetside template in the game starts on the site with its objective inside it, and gives the site back.
            await server.WaitAssertion(() =>
            {
                var planetside = proto.EnumeratePrototypes<WGContractPrototype>().Where(p => p.Objective.Planet != null).ToList();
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

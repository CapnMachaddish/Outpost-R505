#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Caverns;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Caverns;
using Content.Server._WG.Contracts;
using Content.Server._WG.PlanetMap;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server._WG.Xenonids.EggStasis;
using Content.Server._WG.Xenonids.Hive;
using Content.Server._WG.Xenonids.Spoils;
using Content.Server._WG.Xenonids.Wild;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Mind;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared._WG.PlanetMap;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Construction;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.EggStasis;
using Content.Shared._WG.Xenonids.Evolution;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.HiveHeart;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared._WG.Xenonids.Wild;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Research.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>
/// Xenos at home on Aerumna: they grip grids without gravity but die in vacuum, heal faster near a core, heal on wild
/// weeds whatever their hive, and the wild hive guards itself, leaves spoils and gives up eggs to a stasis case. A wild
/// hive in the cavern grows by level, keeps a bounded brood, pays out by level and is a hunt contract's quarry; a dead
/// xeno is butchered for chitin or dissected for its heart. Played xenos raise what their hive is worth to a hunt. Ghosts
/// take wild xenos from the brood, and a hive shows on the planet map.
/// </summary>
[TestFixture]
public sealed class XenoHomeworldTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestWildHiveRecovery
  parent: WGHiveCoreXenoWild
  components:
  - type: WGWildHive
    broodInterval: 6

- type: entity
  id: WGTestHiveSuccession
  parent: CMXenoHive
  components:
  - type: Hive
    newQueenCooldown: 1
";

    [Test]
    public async Task GripHoldsOnAGridWithoutGravity()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid onGrid = default;
        EntityUid inSpace = default;

        await server.WaitPost(() =>
        {
            entMan.EnsureComponent<GravityComponent>(map.Grid);
            onGrid = entMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            inSpace = entMan.Spawn("CMXenoDrone", new MapCoordinates(new Vector2(200, 200), map.MapId));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var gravity = server.System<SharedGravitySystem>();
            Assert.That(gravity.IsWeightless(onGrid), Is.False, "A xeno on a grid with its gravity off should grip.");
            Assert.That(gravity.IsWeightless(inSpace), "A xeno off any grid should float.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VacuumHurtsAfterTheGrace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var vacuum = await pair.CreateTestMap();
        var air = await pair.CreateTestMap();
        EntityUid exposed = default;
        EntityUid breathing = default;

        await server.WaitPost(() =>
        {
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int) Gas.Oxygen] = 21.824779f;
            moles[(int) Gas.Nitrogen] = 82.10312f;
            server.System<AtmosphereSystem>().SetMapAtmosphere(air.MapUid, false, new GasMixture(moles, Atmospherics.T20C));

            exposed = entMan.SpawnAttachedTo("CMXenoDrone", vacuum.GridCoords);
            breathing = entMan.SpawnAttachedTo("CMXenoDrone", air.GridCoords);
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
            Assert.That(Damage(entMan, exposed), Is.EqualTo(FixedPoint2.Zero), "Vacuum shouldn't hurt within the grace."));

        await pair.RunSeconds(6);
        await server.WaitAssertion(() =>
        {
            Assert.That(Damage(entMan, exposed), Is.GreaterThan(FixedPoint2.New(20)), "Vacuum should hurt after the grace.");
            Assert.That(Damage(entMan, breathing), Is.EqualTo(FixedPoint2.Zero), "Air shouldn't hurt.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HeartStrengthensWeedsNearIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var rivalMap = await pair.CreateTestMap();
        EntityUid near = default;
        EntityUid far = default;
        EntityUid rival = default;

        await server.WaitPost(() =>
        {
            entMan.SpawnAttachedTo("HiveCoreXeno", map.GridCoords);
            near = entMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            far = entMan.Spawn("CMXenoDrone", new MapCoordinates(map.MapCoords.Position + new Vector2(30, 0), map.MapId));

            var pylon = entMan.SpawnAttachedTo("HivePylonXeno", rivalMap.GridCoords);
            entMan.System<SharedXenoHiveSystem>().SetHive(pylon, entMan.Spawn("CMXenoHive", MapCoordinates.Nullspace));
            rival = entMan.SpawnAttachedTo("CMXenoDrone", rivalMap.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var heart = server.System<WGHiveHeartSystem>();
            Assert.That(heart.GetMultiplier(near), Is.InRange(1.45f, 1.5f), "Within one tile of the core.");
            Assert.That(heart.GetMultiplier(far), Is.EqualTo(1f), "The bonus should fade out with distance.");
            Assert.That(heart.GetMultiplier(rival), Is.EqualTo(1f), "Another hive's pylon shouldn't help.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WildWeedsAndXenos()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid drone = default;
        EntityUid wild = default;

        await server.WaitPost(() =>
        {
            entMan.SpawnAttachedTo("WGXenoWeedsWild", map.GridCoords);
            drone = entMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            wild = entMan.Spawn("WGXenoRunnerWild", new MapCoordinates(map.MapCoords.Position + new Vector2(30, 0), map.MapId));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var hives = server.System<SharedXenoHiveSystem>();
            Assert.That(hives.HasHive(drone), "A spawned drone joins the default hive.");
            Assert.That(server.System<SharedXenoWeedsSystem>().IsOnFriendlyWeeds(drone), "Wild weeds should be friendly to it.");
            Assert.That(hives.HasHive(wild), Is.False, "A wild xeno joins no hive.");
            Assert.That(entMan.HasComponent<HTNComponent>(wild), "A wild xeno runs the guard AI.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoreLeavesSpoils()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var core = entMan.SpawnAttachedTo("HiveCoreXeno", map.GridCoords);
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 1300 } };
            server.System<DamageableSystem>().TryChangeDamage(core, damage, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Count(entMan, "HiveCoreXeno"), Is.Zero, "The core should be destroyed.");
            Assert.That(Count(entMan, "WGXenoRoyalJellyJar"), Is.EqualTo(1));
            Assert.That(Count(entMan, "WGXenoChitinChunk"), Is.InRange(1, 2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StasisCaseSealsAndHatches()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid? sealedCase = null;
        EntityUid failing = default;

        await server.WaitPost(() =>
        {
            var egg = entMan.SpawnAttachedTo("WGXenoEggWild", map.GridCoords);
            var user = entMan.Spawn("MobHuman", new MapCoordinates(map.MapCoords.Position + new Vector2(0, 5), map.MapId));
            var emptyCase = entMan.SpawnAttachedTo("WGXenoEggStasisCase", map.GridCoords);
            var stasis = server.System<WGXenoEggStasisSystem>();
            sealedCase = stasis.Seal((emptyCase, entMan.GetComponent<WGXenoEggStasisCaseComponent>(emptyCase)), egg, user);

            failing = entMan.Spawn("WGXenoEggStasisCaseSealed", new MapCoordinates(map.MapCoords.Position + new Vector2(10, 0), map.MapId));
            entMan.GetComponent<WGXenoEggStasisComponent>(failing).Grace = TimeSpan.FromSeconds(1);
            var containers = server.System<SharedContainerSystem>();
            containers.EmptyContainer(containers.GetContainer(failing, "cell_slot"));
        });

        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(sealedCase, Is.Not.Null, "A dormant wild egg should seal in.");
            Assert.That(entMan.EntityExists(sealedCase), "A powered case should keep its egg asleep.");
            Assert.That(entMan.GetComponent<WGXenoEggStasisComponent>(sealedCase!.Value).HatchAt, Is.Null);
            Assert.That(Count(entMan, "WGXenoEggWild"), Is.Zero, "The egg should go into the case.");

            Assert.That(entMan.EntityExists(failing), Is.False, "An unpowered case should hatch after its grace.");
            Assert.That(Count(entMan, "CMXenoParasite"), Is.EqualTo(1), "The egg should hatch a parasite.");
            Assert.That(Count(entMan, "WGXenoEggStasisCase"), Is.EqualTo(1), "An empty case should be left behind.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SameTickActionsTakeOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var stasis = server.System<WGXenoEggStasisSystem>();
            var hands = server.System<SharedHandsSystem>();
            var egg = entMan.SpawnAttachedTo("WGXenoEggWild", map.GridCoords);
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var firstCase = entMan.SpawnAttachedTo("WGXenoEggStasisCase", map.GridCoords);
            var secondCase = entMan.SpawnAttachedTo("WGXenoEggStasisCase", map.GridCoords);
            var filler = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, firstCase) && hands.TryPickupAnyHand(user, filler), "Precondition: both hands full.");

            var sealedCase = stasis.Seal((firstCase, entMan.GetComponent<WGXenoEggStasisCaseComponent>(firstCase)), egg, user);
            Assert.That(sealedCase, Is.Not.Null);
            Assert.That(hands.IsHolding(user, sealedCase), "The sealed case takes the empty case's hand.");
            Assert.That(stasis.Seal((secondCase, entMan.GetComponent<WGXenoEggStasisCaseComponent>(secondCase)), egg, other), Is.Null,
                "An egg already sealed this tick can't be sealed again.");

            var sealedStasis = (sealedCase!.Value, entMan.GetComponent<WGXenoEggStasisComponent>(sealedCase.Value));
            stasis.Hatch(sealedStasis);
            stasis.Hatch(sealedStasis);
            Assert.That(Count(entMan, "CMXenoParasite"), Is.EqualTo(1), "A case breaking twice in a tick hatches once.");

            var runner = entMan.SpawnAttachedTo("CMXenoRunner", map.GridCoords);
            server.System<MobStateSystem>().ChangeMobState(runner, MobState.Dead);
            entMan.QueueDeleteEntity(runner);
            Assert.That(server.System<WGXenoSpoilsSystem>().Dissect((runner, entMan.GetComponent<WGXenoSpoilsComponent>(runner))), Is.Null,
                "A body butchered this tick has no heart left to take.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuardsDropANestedTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid guard = default;

        await server.WaitPost(() =>
        {
            guard = entMan.SpawnAttachedTo("WGXenoRunnerWild", map.GridCoords);
            var host = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            entMan.EnsureComponent<NPCMeleeCombatComponent>(guard).Target = host;
            entMan.EnsureComponent<XenoNestedComponent>(host);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
            Assert.That(entMan.HasComponent<NPCMeleeCombatComponent>(guard), Is.False, "A wild xeno stops hitting a nested host."));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WildHiveGrowsAndPaysByLevel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            Floor(server, map.Grid, 8);
            var hives = server.System<WGWildHiveSystem>();
            var core = entMan.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords);
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            Assert.That(hive.Level, Is.EqualTo(1));
            Assert.That(hive.BroodInterval, Is.EqualTo(TimeSpan.FromMinutes(8)));
            Assert.That(hive.Stored, Has.Count.EqualTo(2), "A new level 1 hive keeps two xenos inside.");

            hives.Wake((core, hive));
            Assert.That(hive.Residents, Has.Count.EqualTo(2), "Waking it lets its brood out.");
            Assert.That(hive.Stored, Is.Empty);
            Assert.That(Count(entMan, "WGXenoEggWild"), Is.EqualTo(2), "Level 1 lays two eggs.");
            Assert.That(Count(entMan, "WallXenoResin") + Count(entMan, "WallXenoResinThick"), Is.EqualTo(5), "Level 1 raises five walls.");

            hives.SetLevel((core, hive), 3);
            hives.Wake((core, hive));
            Assert.That(Count(entMan, "WGXenoEggWild"), Is.EqualTo(6), "Each level lays its own eggs.");
            Assert.That(Count(entMan, "WGHivePylonXenoWild"), Is.EqualTo(1), "Level 3 grows a pylon.");

            hives.Sleep((core, hive));
            Assert.That(hive.Residents, Is.Empty, "Asleep, the brood goes back inside.");
            Assert.That(hive.Stored, Has.Count.EqualTo(2), "Nothing is lost by going inside.");

            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 1300 } };
            server.System<DamageableSystem>().TryChangeDamage(core, damage, true);
            Assert.That(Count(entMan, "WGHiveCoreXenoWild"), Is.Zero, "The core should be destroyed.");
            Assert.That(Count(entMan, "WGXenoRoyalJellyJar"), Is.EqualTo(5), "A level 3 core leaves 2 + 3 jars.");
            Assert.That(Count(entMan, "WGXenoChitinChunk"), Is.EqualTo(4), "A level 3 core leaves 1 + 3 chitin.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Dissection accepts both surgical scalpels and slicing tools, including the medical multitool.</summary>
    [Test]
    public async Task XenoDissectionTools()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var entities = server.EntMan;
            var xeno = entities.SpawnAttachedTo("CMXenoPraetorian", map.GridCoords);
            server.System<MobStateSystem>().ChangeMobState(xeno, MobState.Dead);
            var verbs = server.System<SharedVerbSystem>();
            var hands = server.System<SharedHandsSystem>();

            bool CanDissect(string tool)
            {
                var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
                Assert.That(hands.TryPickupAnyHand(user, entities.SpawnAttachedTo(tool, map.GridCoords)), Is.True);
                return !verbs.GetLocalVerbs(xeno, user, typeof(InteractionVerb))
                    .Single(v => v.Text == Loc.GetString("wg-xeno-dissect-verb")).Disabled;
            }

            Assert.That(CanDissect("OmnimedTool"), Is.True);
            Assert.That(CanDissect("Scalpel"), Is.True);
            Assert.That(CanDissect("CaptainSabre"), Is.True);
            Assert.That(CanDissect("Screwdriver"), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeadXenosButcherOrDissectByTier()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            int Chitin(EntityUid uid) => entMan.TryGetComponent<ButcherableComponent>(uid, out var butcher)
                ? butcher.SpawnedEntities.Where(e => e.PrototypeId == "WGXenoChitinChunk").Sum(e => e.Amount)
                : 0;

            var runner = entMan.SpawnAttachedTo("CMXenoRunner", map.GridCoords);
            var warrior = entMan.SpawnAttachedTo("CMXenoWarrior", map.GridCoords);
            var praetorian = entMan.SpawnAttachedTo("CMXenoPraetorian", map.GridCoords);
            var queen = entMan.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            var larva = entMan.SpawnAttachedTo("CMXenoLarva", map.GridCoords);
            Assert.That(Chitin(runner), Is.EqualTo(2));
            Assert.That(Chitin(warrior), Is.EqualTo(4));
            Assert.That(Chitin(praetorian), Is.EqualTo(6));
            Assert.That(Chitin(queen), Is.EqualTo(12));
            Assert.That(entMan.GetComponent<ButcherableComponent>(queen).SpawnedEntities.Count(e => e.PrototypeId == "WGXenoRoyalJellyJar"),
                Is.EqualTo(2), "A queen butchers into two jars of jelly too.");
            Assert.That(entMan.HasComponent<ButcherableComponent>(larva), Is.False, "A larva has nothing worth taking.");

            var spoils = server.System<WGXenoSpoilsSystem>();
            Assert.That(spoils.Dissect((warrior, entMan.GetComponent<WGXenoSpoilsComponent>(warrior))), Is.Null,
                "A living xeno can't be dissected.");

            server.System<MobStateSystem>().ChangeMobState(warrior, MobState.Dead);
            var heart = spoils.Dissect((warrior, entMan.GetComponent<WGXenoSpoilsComponent>(warrior)));
            Assert.That(heart, Is.Not.Null);
            Assert.That(entMan.GetComponent<MetaDataComponent>(heart!.Value).EntityPrototype?.ID, Is.EqualTo("WGXenoHeartSpecimenT2"));
            Assert.That(entMan.HasComponent<ButcherableComponent>(warrior), Is.False, "A dissected xeno can't be butchered.");
            Assert.That(spoils.Dissect((warrior, entMan.GetComponent<WGXenoSpoilsComponent>(warrior))), Is.Null,
                "A heart comes out once.");

            // A research server pays full for the first heart of a caste and half again for each repeat.
            var second = entMan.SpawnAttachedTo("CMXenoWarrior", map.GridCoords);
            var rnd = entMan.SpawnAttachedTo("ResearchAndDevelopmentServer", map.GridCoords);
            var research = entMan.GetComponent<ResearchServerComponent>(rnd);
            var initialPoints = research.Points;
            var hearts = server.System<WGXenoHeartSystem>();

            (int, int) Feed(EntityUid specimen) =>
                hearts.Feed((specimen, entMan.GetComponent<WGXenoHeartComponent>(specimen)), (rnd, research));

            (int, int) DissectAndFeed(EntityUid xeno)
            {
                server.System<MobStateSystem>().ChangeMobState(xeno, MobState.Dead);
                var specimen = spoils.Dissect((xeno, entMan.GetComponent<WGXenoSpoilsComponent>(xeno)));
                return Feed(specimen!.Value);
            }

            Assert.That(Feed(heart.Value), Is.EqualTo((40000, 0)), "The first warrior heart pays in full.");
            Assert.That(DissectAndFeed(second), Is.EqualTo((20000, 1)), "A second warrior heart pays half.");
            Assert.That(DissectAndFeed(runner), Is.EqualTo((20000, 0)), "Another caste's first heart pays in full.");
            Assert.That(DissectAndFeed(praetorian), Is.EqualTo((70000, 0)));
            Assert.That(DissectAndFeed(queen), Is.EqualTo((150000, 0)));
            Assert.That(research.Points - initialPoints, Is.EqualTo(300000));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HuntBindsToAHiveAndPaysByLevel()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hiveMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            var contracts = entMan.System<WGContractSystem>();
            Assert.That(contracts.PostOffer("WGContractMarshalsHivePurge"), Is.Null, "No hive, no hunt.");

            entMan.EnsureComponent<WGWildHiveRangeComponent>(hiveMap.MapUid);
            var core = entMan.SpawnAttachedTo("WGHiveCoreXenoWild", hiveMap.GridCoords);
            Assert.That(contracts.PostOffer("WGContractMarshalsHivePurge"), Is.Null, "A sheltered core cannot be tracked.");
            server.CfgMan.SetCVar(WGXenoCVars.HiveMaturationSeconds, 0);
            server.System<WGWildHiveSystem>().SetLevel((core, entMan.GetComponent<WGWildHiveComponent>(core)), 3);
            var offer = contracts.PostOffer("WGContractMarshalsHivePurge");
            Assert.That(offer, Is.Not.Null);
            Assert.That(offer!.Quarry, Is.EqualTo(core));
            Assert.That(offer.Count, Is.EqualTo(8), "A level 3 hive is worth 2 per level and 2 for its core.");
            Assert.That(offer.Reward, Is.InRange(150000 + 192000, 165000 + 192000), "Off the worlds there is no hazard pay.");
            Assert.That(contracts.PostOffer("WGContractMarshalsHivePurge"), Is.Null, "A hive is bound to one hunt at a time.");
            Assert.That(contracts.PostOffer("WGContractMarshalsHiveBounty"), Is.Null, "A hive without players gets no bounty.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PlayedXenosRaiseTheirHivesWorth()
    {
        // Dirty: the player keeps a xeno body.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var builtMap = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            int Worth(EntityUid core)
            {
                var ev = new WGContractHuntWorthEvent(0);
                entMan.EventBus.RaiseLocalEvent(core, ref ev);
                return ev.Worth;
            }

            Floor(server, map.Grid, 8);
            var hives = server.System<WGWildHiveSystem>();
            var core = entMan.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords);
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            hives.Wake((core, hive));
            Assert.That(Worth(core), Is.EqualTo(4), "A level 1 wild hive is worth 2 for its level and 2 for its core.");

            var played = hive.Residents[0];
            server.System<MindSystem>().ControlMob(pair.Player!.UserId, played);
            Assert.That(Worth(core), Is.EqualTo(7), "A played tier 1 xeno adds 3.");

            hives.Sleep((core, hive));
            Assert.That(hive.Residents, Is.EqualTo(new[] { played }), "A played xeno stays out and stays in the brood.");
            Assert.That(Worth(core), Is.EqualTo(7));

            // A built core counts its hive's played xenos, a queen most of all.
            var queen = entMan.SpawnAttachedTo("CMXenoQueen", builtMap.GridCoords);
            var built = entMan.SpawnAttachedTo("HiveCoreXeno", builtMap.GridCoords);
            server.System<SharedXenoHiveSystem>().SetSameHive(queen, built);
            Assert.That(Worth(built), Is.EqualTo(2), "A built core with nobody playing is worth its core.");
            server.System<MindSystem>().ControlMob(pair.Player!.UserId, queen);
            Assert.That(Worth(built), Is.EqualTo(10), "A played queen adds 8.");
            Assert.That(Worth(core), Is.EqualTo(4), "The xeno the player left no longer counts.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>New cores share the round deadline. Only natural cores receive protection.</summary>
    [Test]
    public async Task OnlyNaturalCoresHarden()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            Floor(server, map.Grid, 8);
            entities.EnsureComponent<WGWildHiveRangeComponent>(map.MapUid);
            var damage = server.System<DamageableSystem>();
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 100 } };
            var first = entities.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords);
            var built = entities.SpawnAttachedTo("HiveCoreXeno", map.GridCoords.Offset(new Vector2(3, 0)));
            Assert.That(server.CfgMan.GetCVar(WGXenoCVars.HiveMaturationSeconds), Is.EqualTo(3600));
            Assert.That(damage.TryChangeDamage(first, hit), Is.Null);
            Assert.That(damage.TryChangeDamage(built, hit)!.GetTotal().Float(), Is.EqualTo(100));
            var worth = new WGContractHuntWorthEvent(0);
            entities.EventBus.RaiseLocalEvent(built, ref worth);
            Assert.That(worth.Worth, Is.Zero);

            var second = entities.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords.Offset(new Vector2(-3, 0)));
            Assert.That(damage.TryChangeDamage(second, hit), Is.Null);
            server.CfgMan.SetCVar(WGXenoCVars.HiveMaturationSeconds, 0);
            Assert.That(damage.TryChangeDamage(first, hit)!.GetTotal().Float(), Is.EqualTo(100));
            Assert.That(damage.TryChangeDamage(second, hit)!.GetTotal().Float(), Is.EqualTo(100));
            entities.EventBus.RaiseLocalEvent(built, ref worth);
            Assert.That(worth.Worth, Is.EqualTo(2));
            var late = entities.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords.Offset(new Vector2(0, 3)));
            Assert.That(damage.TryChangeDamage(late, hit)!.GetTotal().Float(), Is.EqualTo(100));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HivesGrowByCavernMouthsNotTheGate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        await CavernFixture.EnableCaverns(pair);
        await CavernFixture.DisableClaims(pair);
        var world = await CavernFixture.BuildWorld(pair, "WGSurfaceAerumna");
        var gate = await CavernFixture.Gate(pair, world);
        WGCavernMouth? opened = null;

        await server.WaitAssertion(() =>
        {
            var ground = entMan.GetComponent<WGCavernGroundComponent>(world.Ground);
            var range = entMan.GetComponent<WGWildHiveRangeComponent>(world.Cavern);
            var director = server.System<WGWildHiveDirectorSystem>();
            Assert.That(director.TryGrowHive((world.Ground, ground), (world.Cavern, range)), Is.Null, "No hive grows by the gate.");

            var mouths = server.System<WGCavernMouthSystem>();
            for (var dx = 40; dx <= 120 && opened == null; dx += 8)
            {
                if (mouths.TryOpenMouth((world.Ground, ground), gate.Origin + new Vector2i(dx, 0), out _))
                    opened = ground.Mouths[^1];
            }

            Assert.That(opened, Is.Not.Null, "Precondition: no admin mouth could be opened near the gate.");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var ground = entMan.GetComponent<WGCavernGroundComponent>(world.Ground);
            var range = entMan.GetComponent<WGWildHiveRangeComponent>(world.Cavern);
            // The director may have grown it already in the ticks just run.
            var core = range.Hives.FirstOrDefault();
            if (!core.IsValid())
                core = server.System<WGWildHiveDirectorSystem>().TryGrowHive((world.Ground, ground), (world.Cavern, range)) ?? default;

            Assert.That(core.IsValid(), "A hive should grow by the new mouth.");
            Assert.That(entMan.GetComponent<TransformComponent>(core).MapUid, Is.EqualTo(world.Cavern), "It grows in the cavern.");
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            Assert.That(hive.Mouth, Is.EqualTo(opened!.Origin));
            Assert.That(hive.Marker, Is.Null);
            Assert.That(hive.Signal, Is.Null);
            Assert.That(hive.Maturing, Is.True);
            var hit = new DamageSpecifier { DamageDict = { ["Heat"] = 2000 } };
            server.System<DamageableSystem>().TryChangeDamage(core, hit, ignoreResistances: true);
            Assert.That(entMan.GetComponent<DamageableComponent>(core).TotalDamage, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(entMan.GetComponent<GhostRoleMobSpawnerComponent>(core).AvailableTakeovers, Is.EqualTo(2));
            server.CfgMan.SetCVar(WGXenoCVars.HiveMaturationSeconds, 0);
        });

        await pair.RunSeconds(11);
        await server.WaitAssertion(() =>
        {
            var range = entMan.GetComponent<WGWildHiveRangeComponent>(world.Cavern);
            var core = range.Hives.Single();
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            Assert.That(hive.Maturing, Is.False);
            Assert.That(hive.Marker, Is.Not.Null, "A marker pylon stands on the mouth's lip.");
            var marker = hive.Marker!.Value;
            Assert.That(entMan.GetComponent<TransformComponent>(marker).MapUid, Is.EqualTo(world.Ground), "The marker is on the surface.");

            // On the planet map it is an unknown signal over the spire until someone identifies it, then a hive.
            Assert.That(hive.Signal, Is.Not.Null, "The hive has a site signal.");
            var signal = hive.Signal!.Value;
            Assert.That(entMan.GetComponent<TransformComponent>(signal).MapUid, Is.EqualTo(world.Layers[^1]), "The signal is on the orbit layer.");
            var signalComp = entMan.GetComponent<WGPoiSignalComponent>(signal);
            var groundGrid = entMan.GetComponent<MapGridComponent>(world.Ground);
            var markerTile = server.System<SharedMapSystem>().TileIndicesFor(world.Ground, groundGrid, entMan.GetComponent<TransformComponent>(marker).Coordinates);
            Assert.That(signalComp.Origin, Is.EqualTo(markerTile), "The signal is over the spire.");

            var planetMap = server.System<WGPlanetMapSystem>();
            var record = entMan.TryGetComponent<WGPlanetPoiComponent>(world.Ground, out var poi) ? poi : new WGPlanetPoiComponent();
            Assert.That(planetMap.Sites(world.Ground, record).Last(site => site.Position == markerTile).Kind,
                Is.EqualTo(WGPlanetMapSiteKind.Unknown), "An unvisited hive is an unknown signal.");
            server.System<WGPlanetPoiSystem>().Reveal((signal, signalComp), null);
            var site = planetMap.Sites(world.Ground, record).Last(site => site.Position == markerTile);
            Assert.That(site.Kind, Is.EqualTo(WGPlanetMapSiteKind.Hive), "An identified hive shows as one.");
            Assert.That(site.Name, Is.EqualTo("wg-wild-hive-site-name"));

            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 1300 } };
            server.System<DamageableSystem>().TryChangeDamage(core, damage, true);
            Assert.That(entMan.Deleted(marker) || entMan.IsQueuedForDeletion(marker), "The marker goes with its hive.");
            Assert.That(entMan.Deleted(signal) || entMan.IsQueuedForDeletion(signal), "The signal goes with its hive.");
        });

        await CavernFixture.Teardown(pair, world);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WildHiveOffersItsBroodToGhosts()
    {
        // Dirty: the player keeps a xeno body.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid core = default;
        EntityUid taken = default;

        await server.WaitAssertion(() =>
        {
            Floor(server, map.Grid, 8);
            core = entMan.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords);
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            var role = entMan.GetComponent<GhostRoleComponent>(core);
            Assert.That(entMan.GetComponent<GhostRoleMobSpawnerComponent>(core).AvailableTakeovers, Is.EqualTo(2),
                "A dormant level 1 hive offers a slot for each of its two xenos.");
            Assert.That(role.Taken, Is.False);

            var ghost = entMan.SpawnAttachedTo("MobObserver", map.GridCoords.Offset(new Vector2(6f, 6f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
            Assert.That(server.System<GhostRoleSystem>().Takeover(pair.Player!, role.Identifier), Is.True, "Taking a xeno from the hive failed.");
            taken = pair.Player!.AttachedEntity!.Value;
            Assert.That(entMan.HasComponent<WGXenoWildComponent>(taken), "The ghost became a wild xeno.");
            Assert.That(hive.Residents, Does.Contain(taken), "It joined the brood outside.");
            Assert.That(hive.Stored, Has.Count.EqualTo(1), "It came out of the brood inside.");
        });

        // Its player is a living body by the hive, so the hive wakes and lets the rest out.
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            Assert.That(hive.Stored, Is.Empty);
            Assert.That(entMan.GetComponent<GhostRoleComponent>(core).Taken, Is.True, "A hive with nobody inside offers nothing.");
            var other = hive.Residents.Single(resident => resident != taken);
            Assert.That(entMan.GetComponent<GhostRoleComponent>(other).Taken, Is.False, "A xeno out of the hive is offered to ghosts.");
            Assert.That(entMan.GetComponent<GhostRoleComponent>(taken).Taken, Is.True, "A played one is not.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A wipe leaves the first replacement on schedule and the next on the normal timer after expiry.</summary>
    [Test]
    public async Task MaturingBroodSurvivesASecondLoss()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid core = default;
        WGWildHiveComponent hive = default!;
        await server.WaitAssertion(() =>
        {
            Floor(server, map.Grid, 8);
            entities.EnsureComponent<WGWildHiveRangeComponent>(map.MapUid);
            core = entities.SpawnAttachedTo("WGHiveCoreXenoWild", map.GridCoords);
            hive = entities.GetComponent<WGWildHiveComponent>(core);
            server.System<WGWildHiveSystem>().Wake((core, hive));
            entities.DeleteEntity(hive.Residents[0]);
        });
        await pair.RunSeconds(3);
        var due = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            due = hive.NextBrood;
            entities.DeleteEntity(hive.Residents.Single());
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(hive.NextBrood, Is.EqualTo(due));
            Assert.That(hive.Residents, Is.Empty);
            Assert.That(hive.Stored, Is.Empty);
        });
        await pair.RunSeconds(87);
        await server.WaitAssertion(() =>
        {
            Assert.That(hive.Stored, Has.Count.EqualTo(1));
            Assert.That(entities.GetComponent<GhostRoleMobSpawnerComponent>(core).AvailableTakeovers, Is.EqualTo(1));
            server.CfgMan.SetCVar(WGXenoCVars.HiveMaturationSeconds, 0);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(hive.NextBrood - due, Is.GreaterThanOrEqualTo(TimeSpan.FromMinutes(8)));
            Assert.That(hive.Stored, Has.Count.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The first played Queen tops up an existing reserve once, even across a succession.</summary>
    [Test]
    public async Task FirstQueenReserve()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hiveId = default;
        await server.WaitAssertion(() =>
        {
            Floor(server, map.Grid, 8);
            entities.EnsureComponent<WGWildHiveRangeComponent>(map.MapUid);
            var queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            var hive = server.System<WGXenoHiveBootstrapSystem>().EnsureDefaultHive();
            hiveId = hive.Owner;
            Assert.That(hive.Comp.BurrowedLarva, Is.Zero);
            server.System<SharedXenoHiveSystem>().ChangeBurrowedLarva(hive, 1);
            server.PlayerMan.SetAttachedEntity(pair.Player!, queen);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            var hive = entities.GetComponent<HiveComponent>(hiveId);
            Assert.That(hive.BurrowedLarva, Is.EqualTo(2));
            server.PlayerMan.SetAttachedEntity(pair.Player!, entities.SpawnAttachedTo("MobObserver", map.GridCoords));
            Assert.That(server.System<SharedXenoHiveSystem>().JoinBurrowedLarva((hiveId, hive), pair.Player!), Is.True);
            Assert.That(hive.BurrowedLarva, Is.EqualTo(1));
            var successor = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, successor);
        });
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
            Assert.That(entities.GetComponent<HiveComponent>(hiveId).BurrowedLarva, Is.EqualTo(1)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WildBroodNeedsTimeWithoutLosses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid core = default;
        WGWildHiveComponent hive = default!;
        await server.WaitAssertion(() =>
        {
            Floor(server, map.Grid, 8);
            core = entities.SpawnAttachedTo("WGTestWildHiveRecovery", map.GridCoords);
            hive = entities.GetComponent<WGWildHiveComponent>(core);
            server.System<WGWildHiveSystem>().Wake((core, hive));
            Assert.That(hive.Residents, Has.Count.EqualTo(2));
            var changed = server.System<XenoEvolutionSystem>().DevolveInto(hive.Residents[0], "CMXenoDrone");
            Assert.That(hive.Residents, Does.Contain(changed), "The new caste still occupies the original slot.");
            server.System<MobStateSystem>().ChangeMobState(changed, MobState.Dead);
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(hive.Residents, Has.Count.EqualTo(1));
            entities.DeleteEntity(hive.Residents.Single());
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(hive.Residents, Is.Empty);
            Assert.That(hive.Stored, Is.Empty, "A second loss interrupted the first replacement.");
            Assert.That(entities.GetComponent<GhostRoleComponent>(core).Taken, Is.True);
        });

        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
        {
            Assert.That(hive.Stored, Has.Count.EqualTo(1));
            Assert.That(entities.GetComponent<GhostRoleMobSpawnerComponent>(core).AvailableTakeovers, Is.EqualTo(1));
            Assert.That(entities.GetComponent<GhostRoleComponent>(core).Taken, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LostLesserDroneRestartsPylonTimer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid pylon = default;
        await server.WaitPost(() =>
        {
            Floor(server, map.Grid, 8);
            var queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            pylon = entities.SpawnAttachedTo("HivePylonXeno", map.GridCoords);
            server.System<SharedXenoHiveSystem>().SetSameHive(queen, pylon);
            server.PlayerMan.SetAttachedEntity(pair.Player!, entities.SpawnAttachedTo("MobObserver", map.GridCoords));
        });

        await pair.RunTicksSync(3);
        var previous = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            var role = entities.GetComponent<GhostRoleComponent>(pylon);
            var spawner = entities.GetComponent<HiveLesserSpawnerComponent>(pylon);
            Assert.That(spawner.NextLesserDroneOviCooldown, Is.EqualTo(TimeSpan.FromMinutes(2)));
            previous = spawner.NextLesserDroneAt;
            Assert.That(server.System<GhostRoleSystem>().Takeover(pair.Player!, role.Identifier), Is.True);
            Assert.That(spawner.LiveLesserDrones.Single(), Is.EqualTo(pair.Player!.AttachedEntity));
        });

        await pair.RunSeconds(2);
        await server.WaitPost(() => entities.DeleteEntity(pair.Player!.AttachedEntity!.Value));
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            var spawner = entities.GetComponent<HiveLesserSpawnerComponent>(pylon);
            Assert.That(spawner.LiveLesserDrones, Is.Empty);
            Assert.That(spawner.NextLesserDroneAt, Is.GreaterThan(previous + TimeSpan.FromSeconds(1)));
            Assert.That(entities.GetComponent<GhostRoleComponent>(pylon).Taken, Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task QueenDeathStopsLesserDronesAndDelaysWildSuccessors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid queen = default;
        EntityUid core = default;
        EntityUid drone = default;
        await server.WaitPost(() =>
        {
            Floor(server, map.Grid, 8);
            // The default hive lives in nullspace and can outlast the previous test's map.
            var hives = server.System<XenoHiveSystem>();
            if (hives.GetHiveByName(SharedXenoHiveSystem.DefaultHiveName) is { } previous)
                entities.DeleteEntity(previous.Owner);
            hives.CreateHive(SharedXenoHiveSystem.DefaultHiveName, "WGTestHiveSuccession");
            queen = entities.SpawnAttachedTo("CMXenoQueen", map.GridCoords);
            core = entities.SpawnAttachedTo("HiveCoreXeno", map.GridCoords);
            hives.SetSameHive(queen, core);
            drone = entities.SpawnAttachedTo("WGXenoDroneWild", map.GridCoords);
            var minds = server.System<MindSystem>();
            minds.TransferTo(minds.CreateMind(null), drone);
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<GhostRoleComponent>(core).Taken, Is.False);
            Assert.That(server.System<SharedXenoHiveSystem>().HasHive(drone), Is.False);
            var hive = server.System<SharedXenoHiveSystem>().GetHive(core)!.Value;
            Assert.That(hive.Comp.NewQueenCooldown, Is.EqualTo(TimeSpan.FromSeconds(1)));
            server.System<MobStateSystem>().ChangeMobState(queen, MobState.Dead);
            Assert.That(hive.Comp.NewQueenAt, Is.Not.Null);
            var evo = entities.GetComponent<XenoEvolutionComponent>(drone);
            Assert.That(server.System<XenoEvolutionSystem>().TryEvolve((drone, evo), "CMXenoQueen"), Is.False);
        });

        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<GhostRoleComponent>(core).Taken, Is.True);
            Assert.That(Damage(entities, drone), Is.EqualTo(FixedPoint2.Zero));
            var evo = entities.GetComponent<XenoEvolutionComponent>(drone);
            Assert.That(server.System<XenoEvolutionSystem>().TryEvolve((drone, evo), "CMXenoQueen"), Is.True);
        });
        await pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(drone), Is.True);
            Assert.That(entities.GetComponent<GhostRoleComponent>(core).Taken, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HiveGroundWildlifeDoesNotOfferExtraGhostRoles()
    {
        await using var pair = await PoolManager.GetServerClient();
        await PlanetFixture.EnableFeature(pair);
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = new List<EntityUid>();

        await server.WaitAssertion(() =>
        {
            var surface = server.ProtoMan.Index<WGPlanetSurfacePrototype>("WGSurfaceAerumna");
            var network = server.System<WGPlanetNetworkSystem>().BuildNetwork(surface, Vector2.Zero, "test", null)!.Value;
            layers.AddRange(entMan.GetComponent<WGPlanetNetworkComponent>(network).Layers);
            var ground = layers[0];
            var grid = entMan.GetComponent<MapGridComponent>(ground);
            var hiveFloor = server.ResolveDependency<ITileDefinitionManager>()["WGFloorAerumnaHive"].TileId;
            foreach (var x in new[] { 0, 8, 16 })
            {
                server.System<SharedMapSystem>().SetTile(ground, grid, new Vector2i(x, 0), new Tile(hiveFloor));
                entMan.SpawnAttachedTo("WGFaunaAerumnaHive", new EntityCoordinates(ground, new Vector2(x + 0.5f, 0.5f)));
            }

            // Far enough that the sites spawn, near enough that they may.
            var viewer = new[] { new EntityCoordinates(ground, new Vector2(8f, 40f)) };
            var fauna = server.System<WGPlanetFaunaSystem>();
            for (var i = 0; i < 4; i++)
                fauna.RefreshPopulation(viewer);

            var xenos = 0;
            var query = entMan.EntityQueryEnumerator<WGPlanetWildlifeComponent>();
            while (query.MoveNext(out var uid, out var wildlife))
            {
                if (wildlife.Ground != ground)
                    continue;

                xenos++;
                Assert.That(entMan.HasComponent<WGXenoWildComponent>(uid), $"{entMan.ToPrettyString(uid)} is not a wild caste.");
                Assert.That(entMan.HasComponent<GhostRoleComponent>(uid), Is.False);
                Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(uid), Is.False);
            }

            Assert.That(xenos, Is.GreaterThan(0), "Precondition: the hive ground spawned no wildlife.");
        });

        await PlanetFixture.Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>Lays plating round a grid's origin, out to a radius.</summary>
    private static void Floor(RobustIntegrationTest.ServerIntegrationInstance server, Entity<MapGridComponent> grid, int radius)
    {
        var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
        var maps = server.System<SharedMapSystem>();
        for (var x = -radius; x <= radius; x++)
        for (var y = -radius; y <= radius; y++)
        {
            maps.SetTile(grid, new Vector2i(x, y), new Tile(plating));
        }
    }

    private static FixedPoint2 Damage(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).TotalDamage;
    }

    private static int Count(IEntityManager entMan, string prototype)
    {
        var count = 0;
        var query = entMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototype && !entMan.IsQueuedForDeletion(uid))
                count++;
        }

        return count;
    }
}

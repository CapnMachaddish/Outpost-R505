#nullable enable
using System.Numerics;
using System.Linq;
using Content.IntegrationTests.Tests._WG.Caverns;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.Server._WG.Caverns;
using Content.Server._WG.Contracts;
using Content.Server._WG.Xenonids.EggStasis;
using Content.Server._WG.Xenonids.Spoils;
using Content.Server._WG.Xenonids.Wild;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Mind;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.EggStasis;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.HiveHeart;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Research.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>
/// Xenos at home on Aerumna: they grip grids without gravity but die in vacuum, heal faster near a core, heal on wild
/// weeds whatever their hive, and the wild hive guards itself, leaves spoils and gives up eggs to a stasis case. A wild
/// hive in the cavern grows by level, keeps a bounded brood, pays out by level and is a hunt contract's quarry; a dead
/// xeno is butchered for chitin or dissected for its heart. Played xenos raise what their hive is worth to a hunt.
/// </summary>
[TestFixture]
public sealed class XenoHomeworldTest
{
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
            onGrid = entMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            inSpace = entMan.SpawnEntity("CMXenoDrone", new MapCoordinates(new Vector2(200, 200), map.MapId));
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

            exposed = entMan.SpawnEntity("CMXenoDrone", vacuum.GridCoords);
            breathing = entMan.SpawnEntity("CMXenoDrone", air.GridCoords);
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
            entMan.SpawnEntity("HiveCoreXeno", map.GridCoords);
            near = entMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            far = entMan.SpawnEntity("CMXenoDrone", new MapCoordinates(map.MapCoords.Position + new Vector2(30, 0), map.MapId));

            var pylon = entMan.SpawnEntity("HivePylonXeno", rivalMap.GridCoords);
            entMan.System<SharedXenoHiveSystem>().SetHive(pylon, entMan.SpawnEntity("CMXenoHive", MapCoordinates.Nullspace));
            rival = entMan.SpawnEntity("CMXenoDrone", rivalMap.GridCoords);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var heart = server.System<WGHiveHeartSystem>();
            Assert.That(heart.GetMultiplier(near), Is.GreaterThan(1.9f), "A hiveless core should double regen beside it.");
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
            entMan.SpawnEntity("WGXenoWeedsWild", map.GridCoords);
            drone = entMan.SpawnEntity("CMXenoDrone", map.GridCoords);
            wild = entMan.SpawnEntity("WGXenoRunnerWild", new MapCoordinates(map.MapCoords.Position + new Vector2(30, 0), map.MapId));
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
            var core = entMan.SpawnEntity("HiveCoreXeno", map.GridCoords);
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 1300 } };
            server.System<DamageableSystem>().TryChangeDamage(core, damage, true);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Count(entMan, "HiveCoreXeno"), Is.Zero, "The core should be destroyed.");
            Assert.That(Count(entMan, "WGXenoRoyalJellyJar"), Is.EqualTo(1));
            Assert.That(Count(entMan, "ChitinChunk"), Is.InRange(1, 2));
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
            var egg = entMan.SpawnEntity("WGXenoEggWild", map.GridCoords);
            var user = entMan.SpawnEntity("MobHuman", new MapCoordinates(map.MapCoords.Position + new Vector2(0, 5), map.MapId));
            var emptyCase = entMan.SpawnEntity("WGXenoEggStasisCase", map.GridCoords);
            var stasis = server.System<WGXenoEggStasisSystem>();
            sealedCase = stasis.Seal((emptyCase, entMan.GetComponent<WGXenoEggStasisCaseComponent>(emptyCase)), egg, user);

            failing = entMan.SpawnEntity("WGXenoEggStasisCaseSealed", new MapCoordinates(map.MapCoords.Position + new Vector2(10, 0), map.MapId));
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
            var egg = entMan.SpawnEntity("WGXenoEggWild", map.GridCoords);
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var other = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var firstCase = entMan.SpawnEntity("WGXenoEggStasisCase", map.GridCoords);
            var secondCase = entMan.SpawnEntity("WGXenoEggStasisCase", map.GridCoords);
            var filler = entMan.SpawnEntity("Crowbar", map.GridCoords);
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

            var runner = entMan.SpawnEntity("CMXenoRunner", map.GridCoords);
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
            guard = entMan.SpawnEntity("WGXenoRunnerWild", map.GridCoords);
            var host = entMan.SpawnEntity("MobHuman", map.GridCoords);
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
            var core = entMan.SpawnEntity("WGHiveCoreXenoWild", map.GridCoords);
            var hive = entMan.GetComponent<WGWildHiveComponent>(core);
            Assert.That(hive.Level, Is.EqualTo(1));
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
            Assert.That(Count(entMan, "ChitinChunk"), Is.EqualTo(4), "A level 3 core leaves 1 + 3 chitin.");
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
                ? butcher.SpawnedEntities.Where(e => e.PrototypeId == "ChitinChunk").Sum(e => e.Amount)
                : 0;

            var runner = entMan.SpawnEntity("CMXenoRunner", map.GridCoords);
            var warrior = entMan.SpawnEntity("CMXenoWarrior", map.GridCoords);
            var praetorian = entMan.SpawnEntity("CMXenoPraetorian", map.GridCoords);
            var queen = entMan.SpawnEntity("CMXenoQueen", map.GridCoords);
            var larva = entMan.SpawnEntity("CMXenoLarva", map.GridCoords);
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
            var second = entMan.SpawnEntity("CMXenoWarrior", map.GridCoords);
            server.System<MobStateSystem>().ChangeMobState(second, MobState.Dead);
            server.System<MobStateSystem>().ChangeMobState(runner, MobState.Dead);
            var secondHeart = spoils.Dissect((second, entMan.GetComponent<WGXenoSpoilsComponent>(second)))!.Value;
            var runnerHeart = spoils.Dissect((runner, entMan.GetComponent<WGXenoSpoilsComponent>(runner)))!.Value;
            var rnd = entMan.SpawnEntity("ResearchAndDevelopmentServer", map.GridCoords);
            var research = (rnd, entMan.GetComponent<ResearchServerComponent>(rnd));
            var hearts = server.System<WGXenoHeartSystem>();
            Assert.That(hearts.Feed((heart.Value, entMan.GetComponent<WGXenoHeartComponent>(heart.Value)), research),
                Is.EqualTo((20000, 0)), "The first warrior heart pays in full.");
            Assert.That(hearts.Feed((secondHeart, entMan.GetComponent<WGXenoHeartComponent>(secondHeart)), research),
                Is.EqualTo((10000, 1)), "A second warrior heart pays half.");
            Assert.That(hearts.Feed((runnerHeart, entMan.GetComponent<WGXenoHeartComponent>(runnerHeart)), research),
                Is.EqualTo((10000, 0)), "Another caste's first heart pays in full.");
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
            entMan.SpawnEntity("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            var contracts = entMan.System<WGContractSystem>();
            Assert.That(contracts.PostOffer("WGContractMarshalsHivePurge"), Is.Null, "No hive, no hunt.");

            var core = entMan.SpawnEntity("WGHiveCoreXenoWild", hiveMap.GridCoords);
            server.System<WGWildHiveSystem>().SetLevel((core, entMan.GetComponent<WGWildHiveComponent>(core)), 3);
            var offer = contracts.PostOffer("WGContractMarshalsHivePurge");
            Assert.That(offer, Is.Not.Null);
            Assert.That(offer!.Quarry, Is.EqualTo(core));
            Assert.That(offer.Count, Is.EqualTo(8), "A level 3 hive is worth 2 per level and 2 for its core.");
            Assert.That(offer.Reward, Is.InRange(120000 + 160000, 140000 + 160000), "Off the worlds there is no hazard pay.");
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
            var core = entMan.SpawnEntity("WGHiveCoreXenoWild", map.GridCoords);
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
            var queen = entMan.SpawnEntity("CMXenoQueen", builtMap.GridCoords);
            var built = entMan.SpawnEntity("HiveCoreXeno", builtMap.GridCoords);
            server.System<SharedXenoHiveSystem>().SetSameHive(queen, built);
            Assert.That(Worth(built), Is.EqualTo(2), "A built core with nobody playing is worth its core.");
            server.System<MindSystem>().ControlMob(pair.Player!.UserId, queen);
            Assert.That(Worth(built), Is.EqualTo(10), "A played queen adds 8.");
            Assert.That(Worth(core), Is.EqualTo(4), "The xeno the player left no longer counts.");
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
            Assert.That(hive.Marker, Is.Not.Null, "A marker pylon stands on the mouth's lip.");
            var marker = hive.Marker!.Value;
            Assert.That(entMan.GetComponent<TransformComponent>(marker).MapUid, Is.EqualTo(world.Ground), "The marker is on the surface.");

            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 1300 } };
            server.System<DamageableSystem>().TryChangeDamage(core, damage, true);
            Assert.That(entMan.Deleted(marker) || entMan.IsQueuedForDeletion(marker), "The marker goes with its hive.");
        });

        await CavernFixture.Teardown(pair, world);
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

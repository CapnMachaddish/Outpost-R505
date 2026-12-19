#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Numob;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Numob;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Systems;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared._WG.Barricades;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.Parasite;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>The owner's picks from the 2026-12-18 feedback: parasites, wild xenos, the hellspawn and the stimulant pen.</summary>
[TestFixture]
public sealed class WGFeedbackBatch1218XenoCallsTest : WolfmedGameTest
{
    private const string Parasite = "CMXenoParasite";
    private static readonly ProtoId<DamageTypePrototype> Piercing = "Piercing";

    /// <summary>#2294, #2296: a hatched parasite has an AI only while a host is near, and none in a xeno's hand.</summary>
    [Test]
    public async Task ParasiteThinksOnlyNearHostsTest()
    {
        var map = await Floor(14);
        EntityUid parasite = default, human = default;

        bool Thinks() => SEntMan.HasComponent<HTNComponent>(parasite);

        await Server.WaitPost(() => parasite = SEntMan.SpawnAttachedTo(Parasite, At(map, 0)));
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Thinks(), Is.False, "A parasite with no host near has an AI.");
            human = SEntMan.SpawnAttachedTo("MobHuman", At(map, 9));
        });
        Assert.That(await Until(Thinks, 2f), "A host nine tiles off didn't wake the parasite.");

        await Server.WaitPost(() => SEntMan.DeleteEntity(human));
        Assert.That(await Until(() => !Thinks(), 2f), "The parasite kept its AI with the host gone.");

        await Server.WaitAssertion(() =>
        {
            var drone = SEntMan.SpawnAttachedTo("CMXenoDrone", SEntMan.GetComponent<TransformComponent>(parasite).Coordinates);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(drone, parasite, checkActionBlocker: false),
                "The drone didn't pick the parasite up.");
            SEntMan.SpawnAttachedTo("MobHuman", At(map, 5));
        });
        Assert.That(await Until(Thinks, 2.5f), Is.False, "A held parasite has an AI.");
    }

    /// <summary>#2294, #2296: a hatched parasite climbs onto a host that is lying down, which no leap would hit.</summary>
    [Test]
    public async Task ParasiteTakesDownedHostTest()
    {
        var map = await Floor(8);
        EntityUid human = default;

        await Server.WaitAssertion(() =>
        {
            human = SEntMan.SpawnAttachedTo("MobHuman", At(map, 4));
            Assert.That(SEntMan.System<SharedStunSystem>().TryParalyze(human, TimeSpan.FromMinutes(2), true), "The host didn't go down.");
            SEntMan.SpawnAttachedTo(Parasite, At(map, 0));
        });
        Assert.That(await Until(() => SEntMan.GetComponent<InfectableComponent>(human).BeingInfected, 20f), "The parasite never took the host.");
    }

    /// <summary>A player who takes over a parasite that is climbing onto a host doesn't infect it without choosing to.</summary>
    [Test]
    public async Task TakingOverAParasiteStopsItsAttachTest()
    {
        var map = await Floor(4);
        EntityUid human = default, parasite = default;

        await Server.WaitAssertion(() =>
        {
            human = SEntMan.SpawnAttachedTo("MobHuman", At(map, 1));
            Assert.That(SEntMan.System<SharedStunSystem>().TryParalyze(human, TimeSpan.FromMinutes(2), true), "The host didn't go down.");
            parasite = SEntMan.SpawnAttachedTo(Parasite, At(map, 1));
            SEntMan.RemoveComponent<HTNComponent>(parasite);
            Assert.That(SEntMan.System<SharedXenoParasiteSystem>().TryAttach((parasite, SEntMan.GetComponent<XenoParasiteComponent>(parasite)), human),
                "The parasite didn't start to attach.");
            Assert.That(SEntMan.HasComponent<ActiveDoAfterComponent>(parasite), "The parasite said it was attaching and wasn't.");
            Assert.That(SEntMan.System<SharedXenoParasiteSystem>().TryAttach((parasite, SEntMan.GetComponent<XenoParasiteComponent>(parasite)), human),
                Is.False, "A second attach started on top of the first.");
            Server.PlayerMan.SetAttachedEntity(ServerSession!, parasite);
        });
        Assert.That(await Until(() => SEntMan.GetComponent<InfectableComponent>(human).BeingInfected, 3f), Is.False,
            "The attach went on after a player took the parasite over.");
    }

    /// <summary>A parasite picked up while it climbs onto a host doesn't infect them from the hand.</summary>
    [Test]
    public async Task PickingUpAParasiteStopsItsAttachTest()
    {
        var map = await Floor(4);
        EntityUid human = default;

        await Server.WaitAssertion(() =>
        {
            human = SEntMan.SpawnAttachedTo("MobHuman", At(map, 1));
            Assert.That(SEntMan.System<SharedStunSystem>().TryParalyze(human, TimeSpan.FromMinutes(2), true), "The host didn't go down.");
            var parasite = SEntMan.SpawnAttachedTo(Parasite, At(map, 1));
            Assert.That(SEntMan.System<SharedXenoParasiteSystem>().TryAttach((parasite, SEntMan.GetComponent<XenoParasiteComponent>(parasite)), human),
                "The parasite didn't start to attach.");
            var drone = SEntMan.SpawnAttachedTo("CMXenoDrone", At(map, 1));
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(drone, parasite, checkActionBlocker: false),
                "The drone didn't pick the parasite up.");
        });
        Assert.That(await Until(() => SEntMan.GetComponent<InfectableComponent>(human).BeingInfected, 3f), Is.False,
            "The parasite infected the host from the drone's hand.");
    }

    /// <summary>#2271: a hive's wide swing and area abilities spare a wild xeno; an attack aimed at it lands.</summary>
    [Test]
    public async Task HiveSparesWildXenosTest()
    {
        var map = await Floor(4);
        EntityUid drone = default, wild = default, human = default;

        await Server.WaitAssertion(() =>
        {
            drone = SEntMan.SpawnAttachedTo("CMXenoDrone", At(map, 0));
            wild = SEntMan.SpawnAttachedTo("WGXenoDroneWild", At(map, 1));
            human = SEntMan.SpawnAttachedTo("MobHuman", At(map, 1));
            var hive = SEntMan.Spawn("CMXenoHive", MapCoordinates.Nullspace);
            SEntMan.System<SharedXenoHiveSystem>().SetHive(drone, hive);

            var xeno = SEntMan.System<XenoSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(xeno.CanAreaAttackTarget(drone, wild), Is.False, "An area ability hits a wild xeno.");
                Assert.That(xeno.CanAbilityAttackTarget(drone, wild), "An aimed ability can't hit a wild xeno.");
                Assert.That(xeno.CanAreaAttackTarget(drone, human), "An area ability spares a human.");
                Assert.That(xeno.CanAreaAttackTarget(wild, drone), "A wild xeno's area ability spares the hive.");
            });

            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(drone, true);
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var claws = SEntMan.GetComponent<MeleeWeaponComponent>(drone);
            FixedPoint2 Hurt(EntityUid uid) => SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage;

            claws.NextAttack = SGameTiming.CurTime;
            Assert.That(melee.AttemptHeavyAttack(drone, drone, claws, new List<EntityUid> { wild, human }, At(map, 1)), "The drone didn't swing.");
            Assert.That(Hurt(human), Is.GreaterThan(FixedPoint2.Zero), "The wide swing missed the human.");
            Assert.That(Hurt(wild), Is.EqualTo(FixedPoint2.Zero), "The wide swing hurt the wild xeno.");

            claws.NextAttack = SGameTiming.CurTime;
            Assert.That(melee.AttemptLightAttack(drone, drone, claws, wild), "The drone didn't claw.");
            Assert.That(Hurt(wild), Is.GreaterThan(FixedPoint2.Zero), "A blow aimed at the wild xeno did nothing.");

            // As many as one swing can hit, after a wild xeno that mustn't count as one of them.
            var crowd = Enumerable.Range(0, SharedMeleeWeaponSystem.MaxTargets)
                .Select(_ => SEntMan.SpawnAttachedTo("MobHuman", At(map, 1))).ToList();
            claws.NextAttack = SGameTiming.CurTime;
            Assert.That(melee.AttemptHeavyAttack(drone, drone, claws, crowd.Prepend(wild).ToList(), At(map, 1)), "The drone didn't swing at the crowd.");
            Assert.That(crowd.Count(uid => Hurt(uid) > FixedPoint2.Zero), Is.EqualTo(crowd.Count), "The wild xeno took a target's place.");
        });
    }

    /// <summary>#2228: wild xenos plan through what they can break, and a barricade counts as that.</summary>
    [Test]
    public async Task WildXenosPlanThroughBarricadesTest()
    {
        var map = await Floor(4);

        await Server.WaitPost(() => SEntMan.SpawnAttachedTo("CMBarricadeMetal", At(map, 2)));
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            var pathfinding = SEntMan.System<PathfindingSystem>();
            var wild = SEntMan.SpawnAttachedTo("WGXenoDroneWild", At(map, 0));
            var flags = pathfinding.GetFlags(SEntMan.GetComponent<HTNComponent>(wild).Blackboard);
            Assert.That((flags & PathFlags.Smashing) != 0x0, "Wild xenos don't plan to smash.");

            // It stands on the south edge of its tile.
            var poly = pathfinding.GetPoly(new EntityCoordinates(map.Grid, 2.5f, 0.06f));
            Assert.That(poly, Is.Not.Null, "The barricade's tile has no path data.");
            Assert.That(poly!.Data.Damage, Is.GreaterThan(0f), "A barricade registers no path damage.");
        });
    }

    /// <summary>#2228: wild xenos climb what they can and break the rest, and their paths are priced the same way.</summary>
    [Test]
    public async Task WildXenosSmashOnlyWhatTheyCannotClimbTest()
    {
        var map = await Floor(8);
        EntityUid barricade = default;

        PathfindingBreadcrumbFlag Flags(EntityCoordinates at) =>
            SEntMan.System<PathfindingSystem>().GetPoly(at)?.Data.Flags ?? PathfindingBreadcrumbFlag.None;
        var edge = new EntityCoordinates(map.Grid, 2.5f, 0.06f);
        var stacked = new EntityCoordinates(map.Grid, 7.5f, 0.06f);

        await Server.WaitPost(() =>
        {
            barricade = SEntMan.SpawnAttachedTo("CMBarricadeMetal", At(map, 2));
            SEntMan.SpawnAttachedTo("WGMachineAutodoc", At(map, 4));
            SEntMan.SpawnAttachedTo("Table", At(map, 6));

            // One wired barricade between two bare ones, all with the same collision.
            SEntMan.SpawnAttachedTo("CMBarricadeMetal", At(map, 7));
            var wired = SEntMan.SpawnAttachedTo("CMBarricadeMetal", At(map, 7));
            SEntMan.SpawnAttachedTo("CMBarricadeMetal", At(map, 7));
#pragma warning disable RA0002 // Wired as a finished roll of wire does it.
            SEntMan.GetComponent<BarbedComponent>(wired).IsBarbed = true;
#pragma warning restore RA0002
        });
        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Flags(edge) & PathfindingBreadcrumbFlag.Climb, Is.Not.EqualTo(PathfindingBreadcrumbFlag.None), "A bare barricade can't be climbed.");
            Assert.That(Flags(At(map, 6)) & PathfindingBreadcrumbFlag.Climb, Is.Not.EqualTo(PathfindingBreadcrumbFlag.None), "A table can't be climbed.");
            Assert.That(Flags(At(map, 4)) & PathfindingBreadcrumbFlag.Climb, Is.EqualTo(PathfindingBreadcrumbFlag.None), "Paths lead over an autodoc.");
            Assert.That(Flags(stacked) & PathfindingBreadcrumbFlag.Climb, Is.EqualTo(PathfindingBreadcrumbFlag.None), "A bare barricade hides the wired one beside it.");

            var wild = SEntMan.SpawnAttachedTo("WGXenoDroneWild", At(map, 0));
            var steering = new NPCSteeringComponent { Flags = PathFlags.Climbing | PathFlags.Smashing };
            bool MustSmash(string id, int x) => SEntMan.System<NPCSteeringSystem>()
                .WgMustSmash(wild, steering, new List<EntityUid> { SEntMan.SpawnAttachedTo(id, At(map, x)) });
            Assert.That(MustSmash("Table", 1), Is.False, "It smashes a table it could climb.");
            Assert.That(MustSmash("WGMachineAutodoc", 1), "It waits to climb an autodoc, which lets nobody.");

            var barbed = SEntMan.GetComponent<BarbedComponent>(barricade);
#pragma warning disable RA0002 // Wired as a finished roll of wire does it.
            barbed.IsBarbed = true;
#pragma warning restore RA0002
            var ev = new BarbedStateChangedEvent();
            SEntMan.EventBus.RaiseLocalEvent(barricade, ref ev);
            Assert.That(SEntMan.System<NPCSteeringSystem>().WgMustSmash(wild, steering, new List<EntityUid> { barricade }), "It waits to climb barbed wire.");
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
            Assert.That(Flags(edge) & PathfindingBreadcrumbFlag.Climb, Is.EqualTo(PathfindingBreadcrumbFlag.None), "Paths still lead over a wired barricade."));
    }

    /// <summary>#2228: a wild xeno whose climb is turned down as it starts smashes its way through instead of giving up.</summary>
    [Test]
    public async Task WildXenosSmashWhenTheClimbIsRefusedTest()
    {
        var map = await Floor(5);
        var tables = new List<EntityUid>();
        EntityUid wild = default;

        await Server.WaitPost(() =>
        {
            for (var y = -1; y <= 1; y++)
                tables.Add(SEntMan.SpawnAttachedTo("Table", new EntityCoordinates(map.Grid, 2.5f, y + 0.5f)));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            // A laid floor starts as vacuum, and a xeno in air won't walk onto a tile without any.
            NumobTestKit.FillAir(Pair, map);

            // Only the steering below moves it. Its AI stays on it, switched off, as paths read what it can do from there.
            wild = SEntMan.SpawnAttachedTo("WGXenoDroneWild", At(map, 0));
            var htn = SEntMan.GetComponent<HTNComponent>(wild);
            htn.Enabled = false;
            SEntMan.System<NPCSystem>().WakeNPC(wild, htn);

            // Nothing it starts can run, so every climb passes its checks and is then refused.
            SEntMan.RemoveComponent<DoAfterComponent>(wild);

            var steering = SEntMan.System<NPCSteeringSystem>();
            var component = steering.Register(wild, At(map, 5));
            const PathFlags both = PathFlags.Climbing | PathFlags.Smashing;
            Assert.That(component.Flags & both, Is.EqualTo(both), "Precondition: it can climb and smash.");
            Assert.That(steering.WgMustSmash(wild, component, tables), Is.False, "Precondition: the tables look climbable.");
        });

        var smashed = false;
        var state = string.Empty;
        await NumobTestKit.StayAwake(Pair, async () =>
        {
            smashed = await Until(() =>
            {
                // What it was doing up to the moment it gave up, which clears its path.
                var steering = SEntMan.GetComponentOrNull<NPCSteeringComponent>(wild);
                if (steering is { Status: SteeringStatus.Moving })
                    state = Describe(wild, steering, tables);

                return tables.Exists(table => SEntMan.Deleted(table)
                    || SEntMan.GetComponent<DamageableComponent>(table).TotalDamage > FixedPoint2.Zero);
            }, 20f);
        });
        Assert.That(smashed, $"It gave up at tables it could have smashed. Last seen {state}.");
    }

    /// <summary>Where a steered mob is and what could hold it there, for a failure message.</summary>
    private string Describe(EntityUid mob, NPCSteeringComponent steering, List<EntityUid> tables)
    {
        var hazards = SEntMan.System<MobHazardSystem>();
        var ahead = tables.Where(table => !SEntMan.Deleted(table)).Select(table =>
            $"'{hazards.Explain(mob, SEntMan.GetComponent<TransformComponent>(table).Coordinates)}'");
        var node = steering.CurrentPath.TryPeek(out var next) ? $"{next.Box} {next.Data.Flags}" : "none";
        return $"at {SEntMan.GetComponent<TransformComponent>(mob).LocalPosition}, "
            + $"speed {SEntMan.GetComponent<PhysicsComponent>(mob).LinearVelocity.Length()}, can move {SEntMan.GetComponent<InputMoverComponent>(mob).CanMove}, "
            + $"next node {node}, failed paths {steering.FailedPathCount}, still since {steering.LastStuckTime} of {Server.Timing.CurTime}, smashes until {steering.WgSmashUntil}, "
            + $"must smash {SEntMan.System<NPCSteeringSystem>().WgMustSmash(mob, steering, tables)}, hazards at the tables {string.Join(", ", ahead)}";
    }

    /// <summary>#2228: a row of tables costs a climber that can also smash no more than one that can't.</summary>
    [Test]
    public async Task SmashingClimbersPayForTheClimbTest()
    {
        var map = await Floor(5);
        Task<float?>? climbs = null, both = null;

        await Server.WaitPost(() =>
        {
            for (var y = -1; y <= 1; y++)
                SEntMan.SpawnAttachedTo("Table", new EntityCoordinates(map.Grid, 2.5f, y + 0.5f));
        });
        await RunSeconds(2);
        await Server.WaitPost(() =>
        {
            var wild = SEntMan.SpawnAttachedTo("WGXenoDroneWild", At(map, 0));
            SEntMan.RemoveComponent<HTNComponent>(wild);
            Task<float?> Ask(PathFlags flags) =>
                SEntMan.System<PathfindingSystem>().GetPathDistance(wild, At(map, 5), 0.5f, CancellationToken.None, flags);
            climbs = Ask(PathFlags.Climbing);
            both = Ask(PathFlags.Climbing | PathFlags.Smashing);
        });
        Assert.That(await Until(() => climbs!.IsCompleted && both!.IsCompleted, 10f), "The paths were never found.");

        var price = await climbs!;
        Assert.That(price, Is.Not.Null, "Nothing can climb over the tables.");
        Assert.That(await both!, Is.EqualTo(price!.Value).Within(0.01f), "A climber that can smash pays to smash what it climbs.");
    }

    /// <summary>#2220: xenos speak and understand their own language, and start out in the crew's.</summary>
    [TestCase("CMXenoDrone")]
    [TestCase("CMXenoQueen")]
    public async Task XenosKnowTheirLanguageTest(string xeno)
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(xeno, map.GridCoords);
            var languages = SEntMan.System<LanguageSystem>();
            foreach (var language in new[] { "TauCetiBasic", "Xeno" })
            {
                Assert.That(languages.CanSpeak(uid, language), $"{xeno} can't speak {language}.");
                Assert.That(languages.CanUnderstand(uid, language), $"{xeno} can't understand {language}.");
            }

            Assert.That(SEntMan.GetComponent<LanguageSpeakerComponent>(uid).CurrentLanguage, Is.EqualTo("TauCetiBasic"));
        });
    }

    /// <summary>#2280: the Fervidus hellspawn takes 40% less from bullets and slows later and less; the plain one is as it was.</summary>
    [Test]
    public async Task FervidusHellspawnTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var damageable = SEntMan.System<DamageableSystem>();
            var bullet = new DamageSpecifier(SProtoMan.Index(Piercing), 10);
            foreach (var (id, taken, slowdowns) in new[]
                     {
                         ("WGMobHellspawnFervidus", 6f, new Dictionary<FixedPoint2, float> { [200] = 0.8f, [350] = 0.6f }),
                         ("MobHellspawn", 10f, new Dictionary<FixedPoint2, float> { [60] = 0.7f, [80] = 0.5f }),
                     })
            {
                var uid = SEntMan.SpawnAttachedTo(id, map.GridCoords);
                damageable.TryChangeDamage(uid, bullet);
                Assert.That(SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage.Float(), Is.EqualTo(taken).Within(0.01f), id);
                Assert.That(SEntMan.GetComponent<Content.Shared.Damage.Components.SlowOnDamageComponent>(uid).SpeedModifierThresholds,
                    Is.EquivalentTo(slowdowns), id);
            }
        });
    }

    /// <summary>#2327: the stimulant pen holds 4 u of desoxyephedrine.</summary>
    [Test]
    public async Task StimulantPenDoseTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var pen = SEntMan.SpawnAttachedTo("StimulantAutoInjector", map.GridCoords);
            Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(pen, "pen", out _, out var dose));
            Assert.That(dose!.GetTotalPrototypeQuantity("Desoxyephedrine"), Is.EqualTo(FixedPoint2.New(4)));
            Assert.That(dose.GetTotalPrototypeQuantity("Dylovene"), Is.EqualTo(FixedPoint2.New(10)));
        });
    }

    /// <summary>#2327: the pen keeps the old dose's resistances for a while, then only its speed, and its high lasts no longer for them.</summary>
    [Test]
    public async Task StimulantPenResistsStunsFirstTest()
    {
        const string stabiliser = "WGCombatStabiliser";
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var intoxication = SEntMan.System<WGIntoxicationSystem>();
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var pen = SEntMan.SpawnAttachedTo("StimulantAutoInjector", map.GridCoords);
            Assert.That(solutions.TryGetSolution(pen, "pen", out _, out var dose));
            Assert.That(SEntMan.System<BloodstreamSystem>().TryAddToChemicals(human, dose!.Clone()));
            var drugs = SEntMan.EnsureComponent<WGIntoxicationComponent>(human);
            var traits = new[] { WGDrugTrait.StunResistance, WGDrugTrait.StaminaCritResistance, WGDrugTrait.IgnoreDamageSlowdown };

            intoxication.Tick(0f);
            Assert.That(intoxication.GetTier(drugs, "WGCrystal"), Is.Zero, "The pen gives more than a light dose of crystal.");
            foreach (var trait in traits)
                Assert.That(intoxication.HasTrait(human, trait), $"A fresh pen gives no {trait}.");
            Assert.That(SEntMan.HasComponent<IgnoreSlowOnDamageComponent>(human));

            Assert.That(solutions.TryGetSolution(human, BloodstreamComponent.DefaultChemicalsSolutionName, out var blood, out _));
            Assert.That(solutions.RemoveReagent(blood!.Value, stabiliser, dose.GetTotalPrototypeQuantity(stabiliser)));
            intoxication.Tick(0f);
            Assert.That(intoxication.GetTier(drugs, "WGCrystal"), Is.Zero, "The speed went with the stabiliser.");
            foreach (var trait in traits)
                Assert.That(intoxication.HasTrait(human, trait), Is.False, $"{trait} outlasts the stabiliser.");
            Assert.That(SEntMan.HasComponent<IgnoreSlowOnDamageComponent>(human), Is.False);

            float Seconds(string reagent) => dose.GetTotalPrototypeQuantity(reagent).Float()
                / SProtoMan.Index<ReagentPrototype>(reagent).Metabolisms!["Narcotic"].MetabolismRate.Float();
            Assert.That(Seconds(stabiliser), Is.EqualTo(200f).Within(1f));
            Assert.That(Seconds(stabiliser), Is.LessThan(Seconds("Desoxyephedrine")));
        });
    }

    /// <summary>#2327: the pen's stabiliser resists stuns without counting as a stimulant high.</summary>
    [Test]
    public async Task StabiliserIsNoHighTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var intoxication = SEntMan.System<WGIntoxicationSystem>();
            var human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(SEntMan.System<BloodstreamSystem>().TryAddToChemicals(human, new Solution("WGCombatStabiliser", FixedPoint2.New(2))));
            var drugs = SEntMan.EnsureComponent<WGIntoxicationComponent>(human);

            intoxication.Tick(0f);
            Assert.That(intoxication.HasTrait(human, WGDrugTrait.StunResistance), "The stabiliser resists no stuns.");
            Assert.That(intoxication.IsFamilyHigh(human, WGDrugFamily.Stimulant), Is.False, "The stabiliser counts as a high.");
            Assert.That(intoxication.FamilyPhase(drugs, WGDrugFamily.Stimulant), Is.EqualTo(WGDrugPhase.None));
        });
    }

    /// <summary>A strip of floor with air and gravity, three tiles wide and reaching <paramref name="length"/> tiles east.</summary>
    private async Task<TestMapData> Floor(int length)
    {
        var map = await CreateTestMap();
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            for (var x = -1; x <= length; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);

            var gravity = SEntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            gravity.Enabled = true;
            gravity.Inherent = true;
            SEntMan.Dirty(map.Grid.Owner, gravity);
        });
        return map;
    }

    /// <summary>The middle of the strip's tile <paramref name="x"/>.</summary>
    private static EntityCoordinates At(TestMapData map, int x) => new(map.Grid, new Vector2(x + 0.5f, 0.5f));

    /// <summary>Runs the server until the condition holds, for at most <paramref name="seconds"/>.</summary>
    private async Task<bool> Until(Func<bool> condition, float seconds)
    {
        var met = false;
        for (var tick = 0; tick < seconds * 30 && !met; tick++)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() => met = condition());
        }

        return met;
    }
}

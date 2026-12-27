#nullable enable
using System.Linq;
using Content.Server._WG.Fauna;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.Fluids.EntitySystems;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.Storage.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>Exercise the example prototypes and per-mob progress on a real grid.</summary>
[TestFixture]
public sealed class NumobPatternTest
{
    [TestCase("WGTimidGoat")]
    [TestCase("WGMobCivilian")]
    public async Task FlightAndRecovery(string prototype)
    {
        var output = TestContext.Out;
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() => NumobTestKit.Floor(pair, map, 18, 12, gravity: true));
            await server.WaitRunTicks(2);
            EntityUid mob = default, threat = default;
            void ReportPlan()
            {
                var state = em.GetComponent<MobWaryComponent>(mob).State;
                var tasks = em.GetComponent<HTNComponent>(mob).Plan!.Tasks;
                output.WriteLine($"{prototype} {state}  {string.Join(" -> ", tasks.Select(t => t.Operator.GetType().Name))}");
            }

            await server.WaitAssertion(() =>
            {
                NumobTestKit.FillAir(pair, map);
                mob = em.SpawnAttachedTo(prototype, NumobTestKit.Tile(map, 6, 6));
                // Isolate fear from the pressure escape that a newly laid test floor can trigger.
                em.RemoveComponent<MobHazardComponent>(mob);
                em.System<NumobDebugSystem>().Watch(mob, true);
            });

            bool Escaping() => em.GetComponent<HTNComponent>(mob).Plan?.Tasks.Any(
                t => t.Operator is MobPickBoltOperator or MobCowerOperator) == true;
            bool AtRest() => em.GetComponent<MobWaryComponent>(mob).State == MobWaryState.Calm
                && em.GetComponent<HTNComponent>(mob).Plan != null && !Escaping();

            for (var i = 0; i < timing.TickRate && !AtRest(); i++)
                await server.WaitRunTicks(3);
            await server.WaitAssertion(() =>
            {
                var wary = em.GetComponent<MobWaryComponent>(mob);
                Assert.That(AtRest(), Is.True, "No calm plan before the threat appeared.");
                ReportPlan();
                wary.HoldTime = TimeSpan.FromSeconds(2);
                threat = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 5, 6));
                var at = em.System<SharedTransformSystem>().GetMapCoordinates(threat);
                em.System<MobWarySystem>().Startle((mob, wary), threat, at, true, false);
                Assert.That(wary.State, Is.EqualTo(MobWaryState.Flee));
            });

            for (var i = 0; i < timing.TickRate && !Escaping(); i++)
                await server.WaitRunTicks(3);

            await server.WaitAssertion(() =>
            {
                var debug = em.System<NumobDebugSystem>();
                var explained = debug.Explain(mob);
                Assert.That(debug.Explain(mob), Is.EqualTo(explained));
                Assert.That(Escaping(), Is.True, debug.Explain(mob) + debug.Describe((mob, em.GetComponent<NumobComponent>(mob))));
                ReportPlan();
                em.DeleteEntity(threat);
            });
            for (var i = 0; i < 3 * timing.TickRate && !AtRest(); i++)
                await server.WaitRunTicks(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(AtRest(), Is.True, "No calm plan after the threat disappeared.");
                ReportPlan();
                em.System<NumobDebugSystem>().Watch(mob, false);
            });
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EscapeRespectsTreatment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 6, 6, gravity: true);
            mob = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 2, 2));
            em.RemoveComponent<MobHazardComponent>(mob);
            var chair = em.SpawnAttachedTo("Chair", NumobTestKit.Tile(map, 2, 2));
            var buckle = em.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(mob, mob, chair, popup: false));
        });
        // A newly fastened buckle imposes a cooldown before anyone can undo it.
        await server.WaitRunTicks(server.ResolveDependency<IGameTiming>().TickRate);
        await server.WaitAssertion(() =>
        {
            var doctor = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 2, 3));
            var board = em.GetComponent<HTNComponent>(mob).Blackboard;
            var free = new MobFreeOperator();
            free.Initialize(em.EntitySysManager);
            bool Needed() => free.Plan(board, default).GetAwaiter().GetResult().Valid;
            Assert.That(Needed(), Is.False);
            em.GetComponent<MobWaryComponent>(mob).State = MobWaryState.Flee;
            var claims = em.System<MobErrandSystem>();
            Assert.That(claims.TryClaim(doctor, mob, MobClaimPurpose.Treatment));
            Assert.That(Needed(), Is.False);
            claims.Release(doctor, mob);
            Assert.That(Needed());
            free.Update(board, 0);
            Assert.That(em.GetComponent<BuckleComponent>(mob).BuckledTo, Is.Null);
            var pulling = em.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(doctor, mob));
            Assert.That(Needed());
            free.Update(board, 0);
            Assert.That(em.GetComponent<PullableComponent>(mob).BeingPulled, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EscapeFollowsStorageRules()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 6, 6, gravity: true);
            var mob = NumobTestKit.Mob(em, NumobTestKit.Merc, NumobTestKit.Tile(map, 2, 2));
            var closet = em.SpawnAttachedTo("ClosetMaintenance", NumobTestKit.Tile(map, 2, 3));
            var storage = em.System<SharedEntityStorageSystem>();
            storage.CloseStorage(closet);
            Assert.That(storage.AddToContents(mob, closet));
            var locker = em.GetComponent<EntityStorageComponent>(closet);
            var board = em.GetComponent<HTNComponent>(mob).Blackboard;
            var free = new MobFreeOperator { Combat = true };
            free.Initialize(em.EntitySysManager);
            bool Needed() => free.Plan(board, default).GetAwaiter().GetResult().Valid;

            em.RemoveComponent<MobHazardComponent>(mob);
            var opponent = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 4, 3));
            var timing = server.ResolveDependency<IGameTiming>();
            NumobTestKit.Freeze(em, timing, mob, opponent);
            var morale = em.GetComponent<MobMoraleComponent>(mob);
            morale.State = MobMoraleState.Surrender;
            Assert.That(Needed(), Is.False);
            morale.State = MobMoraleState.Steady;
            Assert.That(Needed());
            free.Update(board, 0);
            Assert.That(locker.Open);
            Assert.That(locker.Contents.Contains(mob), Is.False);

            var sealedCloset = em.SpawnAttachedTo("ClosetMaintenance", NumobTestKit.Tile(map, 3, 4));
            storage.CloseStorage(sealedCloset);
            var sealedLocker = em.GetComponent<EntityStorageComponent>(sealedCloset);
            sealedLocker.OpenOnMove = false;
            Assert.That(storage.AddToContents(mob, sealedCloset));
            free.Combat = false;
            em.EnsureComponent<MobHazardComponent>(mob).HurtUntil = timing.CurTime + TimeSpan.FromSeconds(10);
            Assert.That(Needed());
            free.Update(board, 0);
            Assert.That(sealedLocker.Contents.Contains(mob));
            Assert.That(Needed(), Is.False, "Blocked escape should back off.");
            em.System<MobErrandSystem>().ClearRetry(mob, typeof(MobFreeOperator));
            Assert.That(Needed());
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScriptedDragonWaitsForRecovery()
    {
        var output = TestContext.Out;
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() => NumobTestKit.Floor(pair, map, 14, 8, gravity: true));
            await server.WaitRunTicks(2);
            EntityUid dragon = default, visitor = default;
            await server.WaitAssertion(() =>
            {
                NumobTestKit.FillAir(pair, map);
                dragon = NumobTestKit.Mob(em, "WGPatternDragon", NumobTestKit.Tile(map, 3, 3), awake: true);
                // A short hold cannot end the recovery window before the real wind-up.
                foreach (var ability in em.GetComponent<FaunaAbilitiesComponent>(dragon).Abilities)
                    ability.Hold = TimeSpan.Zero;
                visitor = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 9, 3));
                NumobTestKit.Freeze(em, timing, dragon, visitor);
                em.GetComponent<MobSensesComponent>(dragon).AlertLevel = MobAlertLevel.Engaged;
                Assert.That(em.GetComponent<NumobComponent>(dragon).ActiveTraits.Any(t => t.Id == "WGScriptedAbilities"));
                Assert.That(em.System<MobPatternSystem>().Tick(dragon, visitor, false), Is.EqualTo(HTNOperatorStatus.Continuing));
            });

            var state = em.GetComponent<MobPatternComponent>(dragon);

            await server.WaitAssertion(() =>
            {
                Assert.That(state.Target, Is.EqualTo(visitor), em.System<NumobDebugSystem>().Describe((dragon, em.GetComponent<NumobComponent>(dragon))));
                Assert.That(state.Step, Is.EqualTo(1));
                var fire = em.GetComponent<FaunaProjectileBurstComponent>(dragon).FireAt;
                Assert.That(fire, Is.Not.Null);
                Assert.That(state.Ready, Is.EqualTo(fire!.Value + TimeSpan.FromSeconds(2)));
                Assert.That(em.GetComponent<FaunaChargeComponent>(dragon).PendingTarget, Is.Null);
                output.WriteLine($"WGPatternDragon phase {state.Phase} breath at {fire.Value.TotalSeconds:F2}s, ready at {state.Ready.TotalSeconds:F2}s");
                em.GetComponent<MobSensesComponent>(dragon).NextSense = TimeSpan.Zero;
                em.DeleteEntity(visitor);
            });

            await server.WaitRunTicks(3 * timing.TickRate);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.GetComponent<FaunaAbilitiesComponent>(dragon).HoldUntil, Is.EqualTo(TimeSpan.Zero));
                Assert.That(em.GetComponent<FaunaProjectileBurstComponent>(dragon).FireAt, Is.Null);
                Assert.That(state.Ready, Is.GreaterThan(timing.CurTime));
                // Nine tiles allows only charge in the weighted second phase.
                visitor = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 12, 3));
                em.System<SharedTransformSystem>().SetCoordinates(dragon, NumobTestKit.Tile(map, 3, 3));
                var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 450 } };
                em.System<DamageableSystem>().TryChangeDamage(dragon, hit, ignoreResistances: true);
                NumobTestKit.Freeze(em, timing, dragon, visitor);
                em.GetComponent<MobSensesComponent>(dragon).AlertLevel = MobAlertLevel.Engaged;
                Assert.That(em.System<MobPatternSystem>().Phase((dragon, state)), Is.EqualTo(1));
                Assert.That(em.System<MobPatternSystem>().Tick(dragon, visitor, false), Is.EqualTo(HTNOperatorStatus.Continuing));
                Assert.That(state.Phase, Is.Zero);
                Assert.That(em.GetComponent<FaunaChargeComponent>(dragon).PendingTarget, Is.Null);
            });
            var recovery = state.Ready;
            for (var i = 0; i < 80 && timing.CurTime < recovery; i++)
                await server.WaitRunTicks(3);

            await server.WaitAssertion(() =>
            {
                Assert.That(timing.CurTime, Is.GreaterThanOrEqualTo(recovery));
                Assert.That(em.System<MobPatternSystem>().Tick(dragon, visitor, false), Is.EqualTo(HTNOperatorStatus.Continuing));
                Assert.That(state.Phase, Is.EqualTo(1));
                Assert.That(state.Target, Is.EqualTo(visitor));
                Assert.That(em.GetComponent<FaunaChargeComponent>(dragon).PendingTarget, Is.EqualTo(visitor));
                Assert.That(em.GetComponent<FaunaProjectileBurstComponent>(dragon).FireAt, Is.Null);
                output.WriteLine($"WGPatternDragon phase {state.Phase} charge on replacement target at {timing.CurTime.TotalSeconds:F2}s");
                var heal = new DamageSpecifier { DamageDict = { ["Blunt"] = -450 } };
                em.System<DamageableSystem>().TryChangeDamage(dragon, heal, ignoreResistances: true);
                Assert.That(em.System<FaunaAbilitiesSystem>().HealthLeft(dragon), Is.GreaterThan(0.5f));
                Assert.That(em.System<MobPatternSystem>().Phase((dragon, state)), Is.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task KingCancelsWindupAndResetsWithoutRestockingSummons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid king = default;
        await server.WaitAssertion(() =>
        {
            NumobTestKit.Floor(pair, map, 16, 16);
            king = NumobTestKit.Mob(em, "WGPatternKing", NumobTestKit.Tile(map, 8, 8));
            var target = em.SpawnAttachedTo("MobHuman", NumobTestKit.Tile(map, 10, 8));
            NumobTestKit.Freeze(em, timing, king, target);
            var state = em.GetComponent<MobPatternComponent>(king);
            var system = em.System<MobPatternSystem>();
            Assert.That(system.Tick(king, target, true), Is.EqualTo(HTNOperatorStatus.Continuing));
            Assert.That(state.ExecuteAt, Is.Null);
            system.Tick(king, target, false);
            Assert.That(state.ExecuteAt, Is.GreaterThan(timing.CurTime));
            system.Interrupt(king);
            Assert.That(state.ExecuteAt, Is.Null);
            Assert.That(state.Ready, Is.EqualTo(TimeSpan.Zero));
            state.Started -= TimeSpan.FromSeconds(31);
            system.Tick(king, target, false);
            Assert.That(state.Phase, Is.EqualTo(1));
            state.ExecuteAt = timing.CurTime;
            Assert.That(system.Tick(king, target, false), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(system.Tick(king, target, true), Is.EqualTo(HTNOperatorStatus.Failed));
            Assert.That(state.Ready, Is.GreaterThan(timing.CurTime));
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 600 } };
            em.System<DamageableSystem>().TryChangeDamage(king, hit, ignoreResistances: true);
            em.GetComponent<MobSensesComponent>(king).HostileVisible = false;
            state.LastContact -= state.ResetAfter;
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            var state = em.GetComponent<MobPatternComponent>(king);
            Assert.That(state.Target, Is.Null);
            Assert.That(state.Phase, Is.Zero);
            Assert.That(state.Ready, Is.EqualTo(TimeSpan.Zero));
            Assert.That(em.GetComponent<FaunaPhaseSummonComponent>(king).NextPhase, Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PatternStateAndPhaseOrder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var a = NumobTestKit.Mob(em, "WGPatternDragon", map.GridCoords, awake: true);
            var b = NumobTestKit.Mob(em, "WGPatternDragon", map.GridCoords, awake: true);
            var target = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var state = em.GetComponent<MobPatternComponent>(a);
            var other = em.GetComponent<MobPatternComponent>(b);
            var system = em.System<MobPatternSystem>();
            NumobTestKit.Freeze(em, server.ResolveDependency<IGameTiming>(), a, target);
            state.Phases[0].Steps[0].Actions.Clear();
            Assert.That(other.Phases[0].Steps[0].Actions.Count, Is.EqualTo(1));
            Assert.That(system.Tick(a, target, true), Is.EqualTo(HTNOperatorStatus.Continuing));
            Assert.That(state.Target, Is.Null);
            system.Tick(a, target, false);
            Assert.That(state.Step, Is.EqualTo(1));
            Assert.That(other.Step, Is.Zero);
            NumobTestKit.Freeze(em, server.ResolveDependency<IGameTiming>(), b, target);
            other.Phases[0].Steps[0].Actions.Clear();
            other.Phases[0].Steps[1].Actions.Clear();
            system.Tick(b, target, false);
            Assert.That(other.Step, Is.EqualTo(1));
            var senses = em.GetComponent<MobSensesComponent>(b);
            senses.HostileVisible = false;
            Assert.That(system.Tick(b, target, false), Is.EqualTo(HTNOperatorStatus.Failed));
            other.Ready = TimeSpan.Zero;
            senses.HostileVisible = true;
            system.Tick(b, target, false);
            Assert.That(other.Step, Is.Zero, "A replan should finish the second step and wrap.");
            Assert.That(state.Step, Is.EqualTo(1));
            other.Ready = TimeSpan.Zero;
            system.Tick(b, target, false);
            var replacement = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            senses.Hostile = replacement;
            other.Ready = TimeSpan.Zero;
            system.Tick(b, replacement, false);
            Assert.That(other.Step, Is.EqualTo(1), "A new target should restart from the first step.");
            Assert.That(other.Target, Is.EqualTo(replacement));
            var hit = new DamageSpecifier { DamageDict = { ["Blunt"] = 650 } };
            em.System<DamageableSystem>().TryChangeDamage(a, hit, ignoreResistances: true);
            state.Phases.Add(new MobPatternPhase { HealthAtMost = 0.25f, Steps = { new MobPatternStep() } });
            state.Phases.Add(new MobPatternPhase { Signal = "final", Loop = false, Steps = { new MobPatternStep() } });
            Assert.That(system.Phase((a, state)), Is.EqualTo(2));
            var signal = new MobPatternSignalEvent("final");
            em.EventBus.RaiseLocalEvent(a, ref signal);
            Assert.That(system.Phase((a, state)), Is.EqualTo(3));
            system.Tick(a, target, false);
            Assert.That(state.Phase, Is.Zero, "A transition interrupted recovery.");
            state.Ready = TimeSpan.Zero;
            system.Tick(a, target, false);
            state.Signal = null;
            Assert.That(system.Phase((a, state)), Is.EqualTo(3));
            Assert.That(system.Tick(a, target, false), Is.EqualTo(HTNOperatorStatus.Failed));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CleanerResumesRoute()
    {
        var output = TestContext.Out;
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await NumobTestKit.StayAwake(pair, async () =>
        {
            await server.WaitPost(() => NumobTestKit.Floor(pair, map, 11, 9, gravity: true));
            await server.WaitRunTicks(2);
            EntityUid bot = default, spill = default;
            await server.WaitAssertion(() =>
            {
                NumobTestKit.FillAir(pair, map);
                bot = em.SpawnAttachedTo("WGRouteCleaner", NumobTestKit.Tile(map, 2, 2));
                em.GetComponent<MobPatrolComponent>(bot).Route[1].Wait = TimeSpan.FromMinutes(1);
            });
            var route = em.GetComponent<MobPatrolComponent>(bot);
            for (var i = 0; i < 120 && (route.Index == 0 || route.LeaveAt == null); i++)
                await server.WaitRunTicks(6);
            await server.WaitAssertion(() =>
            {
                Assert.That(route.Index, Is.EqualTo(1));
                Assert.That(route.LeaveAt, Is.GreaterThan(TimeSpan.Zero));
                Assert.That(route.Origin.EntityId, Is.EqualTo(map.Grid.Owner));
                output.WriteLine($"WGRouteCleaner waiting at waypoint {route.Index} on the spawn grid");
                em.System<SharedTransformSystem>().SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(45));
                Assert.That(server.System<PuddleSystem>().TrySpillAt(NumobTestKit.Tile(map, 4, 5),
                    new Solution("Blood", 5), out spill, sound: false));
            });
            for (var i = 0; i < 120 && !em.Deleted(spill); i++)
                await server.WaitRunTicks(5);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.Deleted(spill), Is.True, "Service did not finish.");
                em.System<SharedTransformSystem>().SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(90));
                route.LeaveAt = server.ResolveDependency<IGameTiming>().CurTime;
                Assert.That(route.Index, Is.EqualTo(1));
                output.WriteLine($"WGRouteCleaner removed spill after grid rotation, resuming waypoint {route.Index}");
            });
            for (var i = 0; i < 240 && (route.Index == 1 || !em.HasComponent<NPCSteeringComponent>(bot)); i++)
                await server.WaitRunTicks(2);
            await server.WaitAssertion(() =>
            {
                Assert.That(route.Index, Is.EqualTo(2));
                var steering = em.GetComponent<NPCSteeringComponent>(bot);
                Assert.That(steering.Coordinates, Is.EqualTo(route.Origin));
                output.WriteLine($"WGRouteCleaner walking to waypoint {route.Index} at {steering.Coordinates.Position}");
                // Feed a blocked third stop through MoveTo's failure and plan shutdown paths.
                steering.Status = SteeringStatus.NoPath;
            });
            for (var i = 0; i < 24 && route.Index == 2; i++)
                await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                Assert.That(route.Index, Is.EqualTo(1));
                output.WriteLine($"WGRouteCleaner reversed to waypoint {route.Index} after NoPath");
                route.Mode = MobPatrolMode.Random;
                var patrol = em.System<MobPatrolSystem>();
                patrol.Advance(route, true);
                Assert.That(route.Index, Is.Not.EqualTo(1));
                route.Index = route.Route.Count - 1;
                route.Mode = MobPatrolMode.Loop;
                patrol.Advance(route, true);
                Assert.That(route.Index, Is.Zero);
                route.Index = route.Route.Count - 1;
                route.Mode = MobPatrolMode.Ordered;
                patrol.Advance(route, true);
                Assert.That(route.Index, Is.EqualTo(route.Route.Count));
            });
        });
        await pair.CleanReturnAsync();
    }
}

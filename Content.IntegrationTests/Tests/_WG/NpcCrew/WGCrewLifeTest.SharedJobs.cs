#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.Body.Systems;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators.Combat.Melee;
using Content.Shared._WG.ShipPa;
using Content.Shared.Body.Components;
using Content.Server.Nutrition.Components;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared.Atmos.Components;
using Content.Shared.Disposal.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.CPUJob.JobQueues;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewLifeTest
{
    [Test]
    public async Task EndingOneGrudgeKeepsOtherThreatsAndHistoricalCredit()
    {
        var scene = await Setup();
        var em = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var owner = Crewman(em, scene, "WGCrewDeckhand");
            var crew = em.System<WGCrewSystem>();
            var first = em.SpawnAttachedTo("MobHuman", scene.Origin);
            var second = em.SpawnAttachedTo("MobHuman", scene.Origin);
            var history = em.GetComponent<WGCrewComponent>(owner).Struck;
            Assert.That(crew.Remember(owner, first, struck: true));
            Assert.That(crew.Remember(owner, second));
            Assert.That(history.ContainsKey(second), Is.False);
            Assert.That(crew.Remember(owner, second, struck: true));
            em.System<MobAggroSystem>().Release(owner, first, MobAggroSystem.GrudgeAggro);
            Assert.That(crew.HasGrudge(owner, first), Is.False);
            Assert.That(crew.HasGrudge(owner, second));
            Assert.That(history.Keys, Is.EquivalentTo(new[] { first, second }));
            Assert.That(crew.StruckBy(owner, first), Is.False);
        });
        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationReadinessAndFootworkPrecedeTheirActions()
    {
        var scene = await Setup();
        var server = scene.Pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var guard = Crewman(em, scene, "WGCrewDeckhand");
            var cleaner = Crewman(em, scene, "WGCrewJanitor", 1);
            em.EnsureComponent<ShipAlertComponent>(scene.Grid).GeneralQuarters = true;

            HTNPlan Plan(EntityUid mob, string compound)
            {
                var job = new HTNPlanJob(1, server.ResolveDependency<IPrototypeManager>(),
                    new HTNCompoundTask { Task = compound }, em.GetComponent<HTNComponent>(mob).Blackboard.ShallowClone(), null);
                for (var i = 0; i < 50 && job.Status is JobStatus.Pending or JobStatus.Paused; i++)
                    job.Run();
                Assert.That(job.Exception, Is.Null);
                Assert.That(job.Result, Is.Not.Null, compound);
                return job.Result!;
            }

            var armed = Plan(guard, "WGCrewStationsCompound").Tasks;
            var peaceful = Plan(cleaner, "WGCrewStationsCompound").Tasks;
            Assert.That(armed.First().Operator, Is.TypeOf<MobDrawWeaponOperator>());
            Assert.That(peaceful.First().Operator, Is.TypeOf<MobHolsterWeaponOperator>());
            Assert.That(armed.Last().Operator, Is.TypeOf<MobWaitOperator>());
            Assert.That(peaceful.Last().Operator, Is.TypeOf<MobWaitOperator>());

            em.EnsureComponent<MobMeleeFootworkComponent>(guard);
            var board = em.GetComponent<HTNComponent>(guard).Blackboard;
            board.SetValue("Target", cleaner);
            var swing = Plan(guard, "WGNumobMeleeFootworkCompound").Tasks;
            Assert.That(swing.Last().Operator, Is.TypeOf<MeleeOperator>());
            Assert.That(swing.First().Operator, Is.TypeOf<MeleeFootworkOperator>());
            var footwork = (MeleeFootworkOperator) swing.First().Operator;
            footwork.Startup(board);
            Assert.That(em.HasComponent<ActiveMeleeFootworkComponent>(guard));
            footwork.ConditionalShutdown(board);
            Assert.That(em.HasComponent<ActiveMeleeFootworkComponent>(guard), Is.False);
        });
        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task AirAndBreakPlansFromCrewRoot()
    {
        var scene = await Setup();
        var server = scene.Pair.Server;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var owner = Crewman(em, scene, "WGCrewDeckhand");
            var htn = em.GetComponent<HTNComponent>(owner);
            var jobs = em.System<MobJobSystem>();
            var air = em.EnsureComponent<MobEvaComponent>(owner);
            var timing = server.ResolveDependency<IGameTiming>();
            var source = em.SpawnAttachedTo("DoubleEmergencyOxygenTankFilled", scene.Origin);
            var supply = em.SpawnAttachedTo("OxygenCanister", scene.Origin.Offset(new System.Numerics.Vector2(0, 0.8f)));
            var errands = em.System<MobErrandSystem>();
            var job = jobs.Jobs["MobEva"];
            Assert.That(htn.RootTask.Task, Is.EqualTo("WGCrewCompound"));

            HTNPlan Plan()
            {
                jobs.Invalidate(owner);
                var plan = new HTNPlanJob(1, server.ResolveDependency<IPrototypeManager>(), htn.RootTask,
                    htn.Blackboard.ShallowClone(), null);
                for (var i = 0; i < 50 && plan.Status is JobStatus.Pending or JobStatus.Paused; i++)
                    plan.Run();
                Assert.That(plan.Exception, Is.Null);
                Assert.That(plan.Status, Is.EqualTo(JobStatus.Finished));
                Assert.That(plan.Result, Is.Not.Null);
                return plan.Result!;
            }

            foreach (var stage in new[] { MobEvaStage.SafeAir, MobEvaStage.Spare, MobEvaStage.Refill })
            {
                air.Errand = stage;
                air.Source = stage switch
                {
                    MobEvaStage.Spare => source,
                    MobEvaStage.Refill => supply,
                    _ => null,
                };
                air.Destination = scene.Origin;
                air.ErrandRevision++;
                air.ErrandUntil = timing.CurTime + TimeSpan.FromMinutes(1);
                if (stage == MobEvaStage.Spare)
                    Assert.That(errands.TryClaim(owner, source, MobClaimPurpose.None, revision: air.ErrandRevision));
                var plan = Plan();
                Assert.That(plan.Tasks.Any(task => task.Operator is MobPickJobGoalOperator), Is.True, stage.ToString());
                Assert.That(plan.Tasks.Last().Operator, Is.TypeOf<MobJobStepOperator>());
                Assert.That(plan.Effects.Any(e => e?.GetValueOrDefault(NumobBlackboard.JobGoalStage) as string == stage.ToString()));

                // The connected tank or the one internals would pick can differ from the spare.
                var filling = stage == MobEvaStage.Refill
                    ? em.GetComponent<InternalsComponent>(owner).GasTankEntity
                      ?? em.System<InternalsSystem>().FindBestGasTank(owner)!.Value.Owner
                    : source;
                var pressure = em.GetComponent<GasTankComponent>(filling).Air.Pressure;
                if (stage == MobEvaStage.Refill)
                    air.RefillPressure = pressure + 100f;
                Assert.That(job.Act(owner, stage.ToString()), Is.EqualTo(HTNOperatorStatus.Finished), stage.ToString());
                Assert.That(air.Errand, Is.EqualTo(MobEvaStage.None));
                if (stage == MobEvaStage.Spare)
                {
                    Assert.That(em.System<InventorySystem>().TryGetSlotEntity(owner, air.TankSlot, out var worn));
                    Assert.That(worn, Is.EqualTo(source));
                    Assert.That(errands.Claimant(source), Is.Null);
                }
                if (stage == MobEvaStage.Refill)
                    Assert.That(em.GetComponent<GasTankComponent>(filling).Air.Pressure, Is.GreaterThan(pressure));
            }

            air.Errand = MobEvaStage.Refill;
            air.ErrandRevision++;
            air.Source = supply;
            air.ErrandUntil = timing.CurTime + TimeSpan.FromMinutes(1);
            air.NextRefillSearch = TimeSpan.Zero;
            em.DeleteEntity(supply);
            // Keep the idle fallback at the post so the synchronous planner need not pathfind a patrol.
            var alert = em.EnsureComponent<ShipAlertComponent>(scene.Grid);
            alert.GeneralQuarters = true;
            Assert.That(Plan().Tasks.Any(task => task.Operator is MobJobStepOperator), Is.False);
            alert.GeneralQuarters = false;
            Assert.That(job.Act(owner, nameof(MobEvaStage.Refill)), Is.EqualTo(HTNOperatorStatus.Failed));
            job.GoalUnreachable(owner, MobJobFailure.NoPath);
            Assert.That(air.Errand, Is.EqualTo(MobEvaStage.None));
            Assert.That(air.NextRefillSearch, Is.GreaterThan(timing.CurTime));

            var seat = em.SpawnAttachedTo("Chair", scene.Origin);
            var worker = em.EnsureComponent<MobWorkerComponent>(owner);
            Assert.That(em.System<MobWorkBoardSystem>().TryStartBreak((owner, worker)));
            var wait = Plan().Tasks.Select(t => t.Operator).ToList();
            Assert.That(wait.FindIndex(op => op is MobSitOperator), Is.GreaterThanOrEqualTo(0));
            Assert.That(wait.FindIndex(op => op is MobWaitOperator), Is.GreaterThan(wait.FindIndex(op => op is MobSitOperator)));
            Assert.That(em.System<MobErrandSystem>().Claimant(seat), Is.Null);
        });
        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisposalPreservesToolsWhenBinRefusesOrDisappears()
    {
        var scene = await Setup();
        var em = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var worker = Crewman(em, scene, "WGCrewDeckhand");
            var bin = em.SpawnAttachedTo("DisposalUnit", scene.Origin.Offset(new System.Numerics.Vector2(0, 1)));
            if (!em.GetComponent<TransformComponent>(bin).Anchored)
                em.System<SharedTransformSystem>().AnchorEntity(bin);
            var board = em.GetComponent<HTNComponent>(worker).Blackboard;
            board.SetValue(NumobBlackboard.Place, bin);
            var hands = em.System<SharedHandsSystem>();
            var containers = em.System<SharedContainerSystem>();
            var tool = em.SpawnAttachedTo("Wrench", scene.Origin);
            Assert.That(hands.TryPickupAnyHand(worker, tool));
            var cleanup = new MobDisposeMealOperator();
            cleanup.Initialize(em.EntitySysManager);

            EntityUid DisposeWrapper()
            {
                var wrapper = em.SpawnAttachedTo("FoodPacketChipsTrash", scene.Origin);
                Assert.That(hands.TryPickupAnyHand(worker, wrapper));
                board.SetValue(NumobBlackboard.Meal, wrapper);
                Assert.That(cleanup.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Finished));
                Assert.That(board.ContainsKey(NumobBlackboard.Meal), Is.False);
                Assert.That(hands.IsHolding(worker, wrapper, out _), Is.False);
                Assert.That(hands.IsHolding(worker, tool, out _));
                return wrapper;
            }

            var first = DisposeWrapper();
            Assert.That(containers.TryGetContainingContainer(first, out var stored) && stored.Owner == bin);
            // A disposal lights up as full on its first insertion. Its blacklist actually refuses new items.
            em.GetComponent<DisposalUnitComponent>(bin).Blacklist = new EntityWhitelist { Components = new[] { "Item" } };
            var refused = DisposeWrapper();
            Assert.That(containers.IsEntityInContainer(refused), Is.False);
            Assert.That(em.System<MobErrandSystem>().Rejected(worker, refused));
            em.DeleteEntity(bin);
            var missing = DisposeWrapper();
            Assert.That(containers.IsEntityInContainer(missing), Is.False);
            Assert.That(em.System<MobErrandSystem>().Rejected(worker, missing));
        });
        await scene.Pair.CleanReturnAsync();
    }

    [Test]
    public async Task SharedPostsAndMealCleanup()
    {
        var scene = await Setup();
        var em = scene.Pair.Server.EntMan;
        await scene.Pair.Server.WaitAssertion(() =>
        {
            var first = Crewman(em, scene, "WGCrewDeckhand");
            var second = Crewman(em, scene, "WGCrewDeckhand", 1);
            var third = Crewman(em, scene, "WGCrewDeckhand", 2);
            var post = em.SpawnAttachedTo("WGCivilianDesk", scene.Origin);
            var claims = em.System<MobErrandSystem>();
            bool Take(EntityUid mob, int priority, int revision) =>
                claims.TryClaim(mob, post, MobClaimPurpose.Workplace, priority, revision: revision, capacity: 2);
            Assert.That(Take(first, 1, 1));
            Assert.That(Take(second, 2, 1));
            Assert.That(Take(third, 1, 1), Is.False);
            Assert.That(Take(third, 3, 1));
            Assert.That(claims.Occupied(post), Is.EqualTo(2));
            Assert.That(Take(first, 4, 2));
            claims.Release(first, post, 1);
            Assert.That(claims.Owns(first, post, MobClaimPurpose.Workplace, 2));
            Assert.That(claims.Owns(third, post, MobClaimPurpose.Workplace, 1));
            Assert.That(claims.Occupied(post), Is.EqualTo(2));

            var hands = em.System<SharedHandsSystem>();
            var tool = em.SpawnAttachedTo("Wrench", scene.Origin);
            var snack = em.SpawnAttachedTo("FoodSnackChips", scene.Origin);
            Assert.That(hands.TryPickupAnyHand(first, tool));
            Assert.That(hands.TryPickupAnyHand(first, snack));
            var board = em.GetComponent<HTNComponent>(first).Blackboard;
            em.EnsureComponent<MobWorkerComponent>(first);
            board.SetValue(NumobBlackboard.Meal, snack);
            em.System<FoodSystem>().DeleteAndSpawnTrash(em.GetComponent<FoodComponent>(snack), snack, first);
            var wrapper = board.GetValue<EntityUid>(NumobBlackboard.Meal);
            Assert.That(wrapper, Is.Not.EqualTo(snack));
            Assert.That(hands.IsHolding(first, wrapper, out _));
            var cleanup = new MobDisposeMealOperator();
            cleanup.Initialize(em.EntitySysManager);
            Assert.That(cleanup.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(hands.IsHolding(first, tool, out _));
            Assert.That(hands.IsHolding(first, wrapper, out _), Is.False);
            Assert.That(board.ContainsKey(NumobBlackboard.Meal), Is.False);

            var other = em.SpawnAttachedTo("FoodPacketChipsTrash", scene.Origin);
            Assert.That(hands.TryPickupAnyHand(first, other));
            board.SetValue(NumobBlackboard.Meal, tool);
            Assert.That(cleanup.Update(board, 0), Is.EqualTo(HTNOperatorStatus.Finished));
            Assert.That(hands.IsHolding(first, tool, out _));
            Assert.That(hands.IsHolding(first, other, out _), "Unrelated trash must not count as this meal.");

            var tile = new Robust.Shared.Maths.Vector2i(1, 0);
            Assert.That(claims.TryClaimTile(first, scene.Grid, tile, TimeSpan.FromMinutes(1)));
            var states = em.System<MobStateSystem>();
            states.ChangeMobState(first, MobState.Dead);
            Assert.That(claims.TryClaim(first, tool), Is.False);
            states.ChangeMobState(first, MobState.Alive);
            Assert.That(claims.TileClaimedByOther(third, scene.Grid, tile), Is.False);
            Assert.That(claims.Occupied(post), Is.EqualTo(1));
            Assert.That(claims.Claimant(post), Is.EqualTo(third));
        });
        await scene.Pair.CleanReturnAsync();
    }
}

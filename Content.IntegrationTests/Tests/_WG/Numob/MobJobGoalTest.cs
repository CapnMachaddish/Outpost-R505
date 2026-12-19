#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators;
using Content.Server.NPC.Pathfinding;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>A job's walk tells its job when it starts and how its plan ended, so the job can clean up an interrupted step.</summary>
[TestFixture]
[TestOf(typeof(MobPickJobGoalOperator))]
public sealed class MobJobGoalTest
{
    private static void Apply(NPCBlackboard board, Dictionary<string, object>? effects)
    {
        foreach (var (key, value) in effects!)
            board.SetValue(key, value);
    }

    /// <summary>The goal node plans the job's goal and range, starts it, and ends it as interrupted, finished or failed.</summary>
    [Test]
    public async Task GoalEndTellsTheJobHowThePlanEndedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var probe = server.System<NumobJobProbeSystem>();

        try
        {
            await server.WaitAssertion(() =>
            {
                var entMan = server.EntMan;
                var mob = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
                var htn = entMan.GetComponent<HTNComponent>(mob);
                var blackboard = htn.Blackboard;
                var running = htn.Plan;
                var goal = new MobPickJobGoalOperator { Job = NumobJobProbeSystem.Name, RangeKey = "WGTestJobRange" };
                goal.Initialize(entMan.EntitySysManager);

                var (valid, effects) = goal.Plan(blackboard, default).GetAwaiter().GetResult();
                Assert.Multiple(() =>
                {
                    Assert.That(valid, Is.True, "the goal node did not plan the job's goal");
                    Assert.That(effects![goal.TargetKey], Is.EqualTo(entMan.GetComponent<TransformComponent>(mob).Coordinates));
                    Assert.That(effects[goal.RangeKey!], Is.EqualTo(NumobJobProbeSystem.Range), "the job's range was not passed on");
                });

                void Start()
                {
                    Apply(blackboard, effects);
                    goal.Startup(blackboard);
                }

                Start();
                Assert.That(probe.Started, Does.Contain(mob), "the job was not told its walk started");

                var plan = new HTNPlan(
                    new List<HTNPrimitiveTask> { new() { Operator = goal } },
                    new List<int>(),
                    new List<Dictionary<string, object>?> { null });
                htn.Plan = plan;
                try
                {
                    goal.PlanShutdown(blackboard);
                    Assert.That(probe.Ended.GetValueOrDefault(mob), Is.EqualTo(MobJobEnd.Interrupted), "a plan cut off midway did not end interrupted");

                    Start();
                    blackboard.SetValue(NumobBlackboard.PlanFailed, true);
                    goal.PlanShutdown(blackboard);
                    Assert.That(probe.Ended.GetValueOrDefault(mob), Is.EqualTo(MobJobEnd.Failed), "a failed plan did not end failed");
                    blackboard.Remove<bool>(NumobBlackboard.PlanFailed);

                    Start();
                    plan.Index = plan.Tasks.Count;
                    goal.PlanShutdown(blackboard);
                    Assert.That(probe.Ended.GetValueOrDefault(mob), Is.EqualTo(MobJobEnd.Finished), "a plan run to its end did not end finished");
                }
                finally
                {
                    htn.Plan = running;
                }
            });
        }
        finally
        {
            probe.Clear();
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A temporarily unavailable higher job yields, then takes over the same walk branch when ready.</summary>
    [Test]
    public async Task BlockedJobYieldsAndResumes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var probe = server.System<NumobJobProbeSystem>();
        var jobs = server.System<MobJobSystem>();
        try
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 8, 3, gravity: true);
                var mob = NumobTestKit.Mob(em, "WGMobCivilian", NumobTestKit.Tile(map, 1, 1));
                var desk = em.SpawnAttachedTo("WGCivilianDesk", NumobTestKit.Tile(map, 6, 1));
                var worker = em.GetComponent<MobWorkerComponent>(mob);
                worker.Post = desk;
                worker.Revision++;
                probe.Goals[mob] = map.GridCoords;
                var htn = em.GetComponent<HTNComponent>(mob);
                var board = htn.Blackboard.ShallowClone();
                var pick = new MobPickJobGoalOperator();
                pick.Initialize(em.EntitySysManager);
                var step = new MobJobStepOperator();
                step.Initialize(em.EntitySysManager);
                var lower = pick.Plan(board, default).GetAwaiter().GetResult().Effects!;
                Assert.That(lower[NumobBlackboard.JobGoal], Is.EqualTo(NumobJobProbeSystem.Name));
                Apply(board, lower);
                Assert.That(step.Plan(board, default).GetAwaiter().GetResult().Valid);
                pick.Startup(board);
                Assert.That(server.System<MobErrandSystem>().TryClaim(mob, desk, MobClaimPurpose.Workplace,
                    revision: worker.Revision));
                var higher = pick.Plan(htn.Blackboard, default).GetAwaiter().GetResult().Effects!;
                Assert.That(higher[NumobBlackboard.JobGoal], Is.EqualTo("Rounds"));
                HTNPlan Plan(Dictionary<string, object> effects) => new(new List<HTNPrimitiveTask> { new() { Operator = pick } },
                    new List<int> { 2, 0 }, new List<Dictionary<string, object>?> { effects });
                Assert.That(jobs.Outranks(mob, Plan(lower), Plan(higher)));
                Assert.That(jobs.Outranks(mob, Plan(lower), Plan(lower)), Is.False);
                pick.PlanShutdown(board);
            });
        }
        finally
        {
            probe.Clear();
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CancellationAndLateShutdownRespectWalkIdentity()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var probe = server.System<NumobJobProbeSystem>();
        var jobs = server.System<MobJobSystem>();
        EntityUid mob = default;
        try
        {
            await server.WaitAssertion(() =>
            {
                var em = server.EntMan;
                mob = NumobTestKit.Mob(em, "MobCow", map.GridCoords);
                var board = em.GetComponent<HTNComponent>(mob).Blackboard;
                var pick = new MobPickJobGoalOperator { Job = NumobJobProbeSystem.Name };
                pick.Initialize(em.EntitySysManager);
                probe.Goals[mob] = map.GridCoords;
                var old = board.ShallowClone();
                Apply(old, pick.Plan(old, default).GetAwaiter().GetResult().Effects);
                pick.Startup(old);
                probe.Revision++;
                Apply(board, pick.Plan(board, default).GetAwaiter().GetResult().Effects);
                pick.Startup(board);
                pick.PlanShutdown(old);
                Assert.That(probe.Ended, Is.Empty);
                Assert.That(jobs.IsWalking(mob, probe), Is.True, "Late shutdown ended the replacement walk.");
                probe.Goals.Remove(mob);
                jobs.Invalidate(mob);
                Assert.That(pick.Update(board, 0f), Is.EqualTo(HTNOperatorStatus.Failed));
            });
            await server.WaitRunTicks(90);
            await server.WaitAssertion(() => Assert.That(jobs.IsWalking(mob, probe), Is.False,
                "The stage changed to idle without a replacement or revision change."));
        }
        finally
        {
            probe.Clear();
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SharedWalkRequestsOnePathThenReusesSteering()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var probe = server.System<NumobJobProbeSystem>();
        var destination = NumobTestKit.Tile(map, 8, 2);
        using var cancel = new CancellationTokenSource();
        var pending = new List<Task<(bool Valid, Dictionary<string, object>? Effects)>>();
        EntityUid mob = default;
        MobPickJobGoalOperator pick = default!;
        MoveToOperator move = default!;
        try
        {
            await server.WaitAssertion(() =>
            {
                NumobTestKit.Floor(pair, map, 10, 4, gravity: true);
                mob = NumobTestKit.Mob(em, "MobCow", NumobTestKit.Tile(map, 1, 2));
                probe.Goals[mob] = destination;
                var tasks = server.ProtoMan.Index<HTNCompoundPrototype>("WGNumobJobStepsCompound")
                    .Branches[0].Tasks.OfType<HTNPrimitiveTask>().ToArray();
                pick = (MobPickJobGoalOperator) tasks[0].Operator;
                move = (MoveToOperator) tasks[1].Operator;
                Assert.That(tasks[0].ApplyEffectsOnStartup);
                Assert.That(move.PathfindInPlanning, Is.False);
            });
            await server.WaitRunTicks(90);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.System<PathfindingSystem>().GetPoly(destination), Is.Not.Null);
                var board = em.GetComponent<HTNComponent>(mob).Blackboard;
                em.System<MobJobSystem>().Invalidate(mob);
                // Every A* request waits for the next pathfinding update. Replace the first pending assignment.
                pending.Add(pick.Plan(board, cancel.Token));
                probe.Revision++;
                pending.Add(pick.Plan(board, cancel.Token));
                Assert.That(pending.Count(plan => !plan.IsCompleted), Is.EqualTo(2));
            });
            await server.WaitRunTicks(20);
            await server.WaitAssertion(() =>
            {
                Assert.That(pending.All(plan => plan.IsCompletedSuccessfully));
                Assert.That(pending[0].GetAwaiter().GetResult().Valid, Is.False, "A late result survived reassignment.");
                var (valid, effects) = pending[1].GetAwaiter().GetResult();
                Assert.That(valid);
                Assert.That(effects![move.PathfindKey], Is.TypeOf<PathResultEvent>());
                var board = em.GetComponent<HTNComponent>(mob).Blackboard;
                Apply(board, effects);
                var walk = move.Plan(board, cancel.Token);
                Assert.That(walk.IsCompletedSuccessfully, "Move requested another path.");
                Assert.That(walk.GetAwaiter().GetResult().Valid);
                pick.Startup(board);
                move.Startup(board);
                var steering = em.GetComponent<NPCSteeringComponent>(mob);
                Assert.That(steering.CurrentPath, Is.Not.Empty);
                var replan = pick.Plan(board, cancel.Token);
                Assert.That(replan.IsCompletedSuccessfully, "The same walk requested a fresh path.");
                var again = replan.GetAwaiter().GetResult();
                Assert.That(again.Valid);
                Assert.That(again.Effects!.ContainsKey(move.PathfindKey), Is.False);
                move.ConditionalShutdown(board);
                pick.PlanShutdown(board);
            });
        }
        finally
        {
            probe.Clear();
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DockLegNeverActsAndUndockingCancelsTheWalk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var probe = server.System<NumobJobProbeSystem>();
        try
        {
            await server.WaitAssertion(() =>
            {
                var em = server.EntMan;
                var transform = em.System<SharedTransformSystem>();
                var ship = CargoDeck.Create(em, map, new Vector2(100, 0), 4);
                var station = CargoDeck.Create(em, map, new Vector2(96, 0), 4);
                transform.SetLocalRotation(ship, Angle.FromDegrees(90));
                transform.SetLocalRotation(station, Angle.FromDegrees(90));
                var port = CargoDeck.AddPort(em, ship, new Vector2(1.5f, 3.5f), 180f);
                CargoDeck.Dock(em, port, CargoDeck.AddPort(em, station, new Vector2(1.5f, 0.5f), 0f));
                var mob = NumobTestKit.Mob(em, "MobCow", new EntityCoordinates(ship, new Vector2(1.5f, 2.5f)));
                var destination = new EntityCoordinates(station, new Vector2(1.5f, 3.5f));
                probe.Goals[mob] = destination;
                var jobs = em.System<MobJobSystem>();
                jobs.Invalidate(mob);
                var htn = em.GetComponent<HTNComponent>(mob);
                var board = htn.Blackboard;
                var pick = new MobPickJobGoalOperator { RangeKey = "JobRange" };
                var step = new MobJobStepOperator();
                pick.Initialize(em.EntitySysManager);
                step.Initialize(em.EntitySysManager);
                var pickPlan = pick.Plan(board, default).GetAwaiter().GetResult();
                Assert.That(pickPlan.Valid);
                Apply(board, pickPlan.Effects);
                var leg = board.GetValue<EntityCoordinates>(pick.TargetKey);
                Assert.That(leg.EntityId, Is.EqualTo(station));
                Assert.That(Vector2.Distance(leg.Position, new Vector2(1.5f, 1.5f)), Is.LessThan(0.01f));
                Assert.That(board.GetValue<MobNavigationSystem.DockRoute>(MobPointOperator.RouteKey).Destination,
                    Is.EqualTo(destination));
                Assert.That(board.GetValue<bool>(NumobBlackboard.DirectMoveTarget));
                var plannedStep = step.Plan(board, default).GetAwaiter().GetResult();
                Assert.That(plannedStep.Valid);
                Apply(board, plannedStep.Effects);
                pick.Startup(board);
                Assert.That(step.Update(board, 0f), Is.EqualTo(HTNOperatorStatus.Finished));
                Assert.That(probe.Acted, Is.False);
                htn.Plan = new HTNPlan(new List<HTNPrimitiveTask> { new() { Operator = pick } },
                    new List<int>(), new List<Dictionary<string, object>?> { pickPlan.Effects });
                em.System<DockingSystem>().Undock((port, em.GetComponent<DockingComponent>(port)));
                em.System<MobNavigationSystem>().Update(0f);
                Assert.That(htn.Plan, Is.Null);
                Assert.That(jobs.IsWalking(mob, probe), Is.False);
                Assert.That(probe.Ended, Is.Empty, "A crossing completed the entire assignment.");
                Assert.That(pick.Plan(board, default).GetAwaiter().GetResult().Valid, Is.False);
                Assert.That(probe.Failures, Is.Zero, "A discarded search must leave its assignment alone.");
                using var token = new CancellationTokenSource();
                htn.PlanningToken = token;
                htn.PlanningJob = new HTNPlanJob(0.003, server.ProtoMan, htn.RootTask, board.ShallowClone(), null, token.Token);
                Assert.That(pick.Plan(board, token.Token).GetAwaiter().GetResult().Valid, Is.False);
                var failures = htn.PlanningJob.WgPathFailures!;
                Assert.That(failures, Has.Count.EqualTo(1));
                Assert.That(probe.Failures, Is.Zero);
                jobs.CommitFailures(mob, failures);
                jobs.CommitFailures(mob, failures);
                Assert.That(probe.Failures, Is.EqualTo(1), "The blocked goal did not back off.");
                htn.PlanningJob = null;
                htn.PlanningToken = null;
                probe.Revision++;
                probe.Goals[mob] = em.GetComponent<TransformComponent>(mob).Coordinates;
                Assert.That(pick.Plan(board, default).GetAwaiter().GetResult().Valid, "Retry leaked to the new assignment.");
            });
        }
        finally
        {
            probe.Clear();
        }
        await pair.CleanReturnAsync();
    }
}

/// <summary>A one-step job that walks the mob to where it stands and records how each walk began and ended.</summary>
public sealed class NumobJobProbeSystem : EntitySystem, IMobJob
{
    /// <summary>The name the goal node calls the job by.</summary>
    public new const string Name = "WGTestNumobJob";

    /// <summary>The range the job gives its goal.</summary>
    public const float Range = 1.25f;

    private static readonly IReadOnlyCollection<string> JobStages = new[] { "Walk" };

    /// <summary>The mobs whose walk started.</summary>
    public readonly List<EntityUid> Started = new();

    /// <summary>How each mob's latest walk ended.</summary>
    public readonly Dictionary<EntityUid, MobJobEnd> Ended = new();
    internal readonly Dictionary<EntityUid, EntityCoordinates> Goals = new();
    internal int Revision;
    internal int Failures;
    internal bool Acted;

    internal void Clear()
    {
        Started.Clear();
        Ended.Clear();
        Goals.Clear();
        Revision = Failures = 0;
        Acted = false;
    }

    string IMobJob.JobName => Name;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Goals.ContainsKey(mob) ? "Walk" : MobJobSystem.Idle;
    int IMobJob.Revision(EntityUid mob) => Revision;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        goal = Goals.GetValueOrDefault(mob, Transform(mob).Coordinates);
        range = Range;
        return true;
    }

    void IMobJob.GoalStarted(EntityUid mob) => Started.Add(mob);

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end) => Ended[mob] = end;

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure) => Failures++;

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        Acted = true;
        return HTNOperatorStatus.Finished;
    }
}

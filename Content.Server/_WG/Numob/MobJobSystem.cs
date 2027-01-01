using System.Linq;
using Content.Shared.GameTicking;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>How the plan with a job's walk ended.</summary>
public enum MobJobEnd : byte
{
    /// <summary>Every task of the plan ran to its end.</summary>
    Finished,

    /// <summary>A task of the plan failed.</summary>
    Failed,

    /// <summary>A better plan, a command or a forced replan cut it off.</summary>
    Interrupted,
}

/// <summary>Where a job sits in a tree: the tree places each category, and priority orders jobs within one.</summary>
public enum MobJobCategory : byte
{
    /// <summary>Everyday work: rounds, cooking, serving.</summary>
    Routine,

    /// <summary>The mob's own needs, such as eating.</summary>
    Needs,

    /// <summary>Assigned duty: repairs, cargo, orders, an arrest.</summary>
    Duty,

    /// <summary>Work that can't wait: a patient, a hold-up.</summary>
    Emergency,
}

/// <summary>Why a job's target could not be reached or worked.</summary>
public enum MobJobFailure : byte
{
    /// <summary>The way is there but blocked for now: try again soon.</summary>
    Blocked,

    /// <summary>No way there at all: leave it a long while.</summary>
    NoPath,

    /// <summary>The worker made no progress toward it.</summary>
    Stalled,
}

/// <summary>Which jobs a tree node takes: by name and by category. An empty list takes any.</summary>
public readonly record struct MobJobFilter(IReadOnlyCollection<string>? Jobs, IReadOnlyCollection<MobJobCategory>? Categories)
{
    /// <summary>Whether the filter takes every job.</summary>
    public bool Any => (Jobs == null || Jobs.Count == 0) && (Categories == null || Categories.Count == 0);

    /// <summary>Whether the job passes the filter.</summary>
    public bool Matches(IMobJob job)
    {
        return (Jobs == null || Jobs.Count == 0 || Jobs.Contains(job.JobName))
               && (Categories == null || Categories.Count == 0 || Categories.Contains(job.Category));
    }
}

/// <summary>
/// A job a mob does in steps, kept by its own entity system: which step it is at, where that step is done and what
/// doing it is. Trees read it with <c>MobJobPrecondition</c>, walk with <c>MobPickJobGoalOperator</c> and act with
/// <c>MobJobStepOperator</c>, so one branch serves every step done the same way. An entity system that implements
/// this is found by <see cref="MobJobSystem"/> without registering.
/// <para>
/// Planning reads <see cref="Stage"/>, <see cref="Goal"/> and <see cref="Revision"/> many times a second and for plans
/// that never run, so they must be cheap and change nothing. A job commits to an assignment in its own update, in
/// <see cref="GoalStarted"/> or in <see cref="Act"/>.
/// </para>
/// </summary>
public interface IMobJob
{
    /// <summary>The name trees call the job by.</summary>
    string JobName { get; }

    /// <summary>Which job a tree that names none takes when the mob has more than one under way: the highest.</summary>
    int Priority => 0;

    /// <summary>The tree slot the job runs in.</summary>
    MobJobCategory Category => MobJobCategory.Routine;

    /// <summary>What the mob's body and gear have to let it do for the job (<see cref="MobSelfSystem"/>).</summary>
    MobAbility Requires(EntityUid mob) => MobAbility.None;

    /// <summary>
    /// How pressing the job is for the mob now, 1 as a rule. A job with more at stake, such as a fire that spreads,
    /// returns more and is taken ahead of others in its category by a mob that weighs its jobs.
    /// </summary>
    float Urgency(EntityUid mob) => 1f;

    /// <summary>Every step the job has, by name.</summary>
    IReadOnlyCollection<string> Stages { get; }

    /// <summary>The step the mob is at; <see cref="MobJobSystem.Idle"/> with nothing under way. Cheap and read-only.</summary>
    string Stage(EntityUid mob);

    /// <summary>
    /// Where the mob walks for its step, and how close counts as there if the job says. False with nowhere to go.
    /// Read-only: planning calls it for plans that never run.
    /// </summary>
    bool Goal(EntityUid mob, out EntityCoordinates goal, out float? range);

    /// <summary>
    /// Which assignment the mob is on: it changes whenever the job gives the mob a new target, so a plan made for an
    /// old one fails and its end can't release the new one. Read-only.
    /// </summary>
    int Revision(EntityUid mob)
    {
        return 0;
    }

    /// <summary>
    /// Does the step the plan was made for, where the mob stands: Finished when it is over, Continuing while the mob
    /// stays at it, Failed to drop the plan. A step with nothing to do once there is over at once.
    /// </summary>
    HTNOperatorStatus Act(EntityUid mob, string stage)
    {
        return HTNOperatorStatus.Finished;
    }

    /// <summary>Only explicitly stationary stages can run when a destination is missing.</summary>
    bool CanActInPlace(EntityUid mob, string stage) => false;

    /// <summary>The walk to the goal starts: the job may commit to the assignment here.</summary>
    void GoalStarted(EntityUid mob)
    {
    }

    /// <summary>The plan with the walk ends, and how. Not called once the assignment it was made for has changed.</summary>
    void GoalEnded(EntityUid mob, MobJobEnd end)
    {
    }

    /// <summary>Planning found no way to the goal of the current assignment; the job may release it and pick another.</summary>
    void GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
    }
}

/// <summary>A failed path belongs to the planning attempt until HTN accepts its result.</summary>
internal readonly record struct MobPathFailure(IMobJob Job, int Revision, string Stage, EntityCoordinates Destination,
    MobJobFailure Failure, object RetryKey, TimeSpan Retry);

/// <summary>
/// The jobs mobs do in steps, by the name trees call them: every entity system that implements <see cref="IMobJob"/>.
/// Also the shared recovery every job uses: per-worker cooldowns on targets it could not reach, progress tracking that
/// tells a stalled walk, and a watch that drops a walk whose assignment changed.
/// </summary>
public sealed partial class MobJobSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobSelfSystem _self = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobWarySystem _wary = default!;
    [Dependency] private MobMoraleSystem _morale = default!;

    /// <summary>The step of a job with nothing under way.</summary>
    public const string Idle = "None";

    /// <summary>The reject list of targets a worker could not reach, only read through <see cref="Avoids"/>.</summary>
    public const string UnreachableKind = "MobJobUnreachable";

    private static readonly TimeSpan BlockedCooldown = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan NoPathCooldown = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StalledCooldown = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WatchGap = TimeSpan.FromSeconds(0.5);

    /// <summary>How much nearer a worker must get to count as progress.</summary>
    private const float ProgressStep = 0.5f;

    private readonly Dictionary<string, IMobJob> _jobs = new();

    /// <summary>Every job, highest priority first, then by name.</summary>
    private readonly List<IMobJob> _byPriority = new();

    /// <summary>Each mob's jobs under way and their steps, worked out once per tick.</summary>
    private readonly Dictionary<EntityUid, ActiveJobs> _active = new();

    /// <summary>The job walks under way and the assignment each was planned for.</summary>
    private readonly Dictionary<EntityUid, (IMobJob Job, int Revision, string Stage)> _walks = new();

    private readonly Dictionary<(EntityUid Mob, string Job), Progress> _progress = new();
    private readonly List<EntityUid> _staleMobs = new();
    private TimeSpan _nextWatch;

    private const int FailureCap = 2048;
    private readonly Dictionary<IMobJob, float> _scores = new();
    private readonly Dictionary<(EntityUid Mob, string Job), (int Count, TimeSpan Until)> _failures = new();

    /// <summary>Orders jobs by <see cref="_scores"/>, best first, then by name.</summary>
    private Comparison<(IMobJob Job, string Stage)> _byScore = default!;

    /// <summary>The job last on top for each mob, for the trace. Kept apart from the cache, which steps clear.</summary>
    private readonly Dictionary<EntityUid, string> _tops = new();

    public override void Initialize()
    {
        base.Initialize();
        foreach (var type in EntityManager.EntitySysManager.GetEntitySystemTypes())
        {
            if (!typeof(IMobJob).IsAssignableFrom(type))
                continue;

            var job = (IMobJob) EntityManager.EntitySysManager.GetEntitySystem(type);
            if (!_jobs.TryAdd(job.JobName, job))
                Log.Error($"{type.Name} and {_jobs[job.JobName].GetType().Name} both call their job {job.JobName}.");
        }

        _byPriority.AddRange(_jobs.Values);
        _byPriority.Sort((a, b) => a.Priority != b.Priority
            ? b.Priority.CompareTo(a.Priority)
            : string.CompareOrdinal(a.JobName, b.JobName));

        _byScore = (a, b) =>
        {
            var order = _scores[b.Job].CompareTo(_scores[a.Job]);
            return order != 0 ? order : string.CompareOrdinal(a.Job.JobName, b.Job.JobName);
        };

        var problems = new List<string>();
        EntityManager.System<NumobRequirementsSystem>().CheckJobs(problems);
        foreach (var problem in problems)
            Log.Error(problem);

        SubscribeLocalEvent<HTNComponent, MobClaimBumpedEvent>(OnClaimBumped);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _active.Clear();
            _walks.Clear();
            _progress.Clear();
            _nextWatch = TimeSpan.Zero;
        });
    }

    /// <summary>Every job, by name.</summary>
    public IReadOnlyDictionary<string, IMobJob> Jobs => _jobs;

    /// <summary>The job of the name.</summary>
    public bool TryGet(string name, out IMobJob job)
    {
        return _jobs.TryGetValue(name, out job!);
    }

    /// <summary>The mob's job under way with the highest priority, and the step it is at. False with none under way.</summary>
    public bool TryGetActiveJob(EntityUid mob, out IMobJob job, out string stage)
    {
        return TryGetActiveJob(mob, default, out job, out stage);
    }

    /// <summary>The mob's job under way with the highest priority that passes the filter, and its step.</summary>
    public bool TryGetActiveJob(EntityUid mob, MobJobFilter filter, out IMobJob job, out string stage)
    {
        foreach (var (candidate, candidateStage) in Active(mob))
        {
            if (!filter.Matches(candidate))
                continue;

            job = candidate;
            stage = candidateStage;
            return true;
        }

        job = default!;
        stage = Idle;
        return false;
    }

    /// <summary>The job of the name, or with an empty name the mob's job under way with the highest priority.</summary>
    public bool TryResolve(EntityUid mob, string name, out IMobJob job)
    {
        return TryResolve(mob, name, default, out job, out _);
    }

    /// <summary>
    /// The job of the name, or with an empty name the mob's highest job under way that passes the filter (from this
    /// tick's cache); and the step it is at.
    /// </summary>
    public bool TryResolve(EntityUid mob, string name, MobJobFilter filter, out IMobJob job, out string stage)
    {
        if (name.Length == 0)
            return TryGetActiveJob(mob, filter, out job, out stage);

        if (!TryGet(name, out job))
        {
            stage = Idle;
            return false;
        }

        // Asked of the job itself, not the cache, so a change earlier in the tick counts.
        stage = job.Stage(mob);
        return true;
    }

    /// <summary>Forgets the mob's cached jobs, after a step that may have changed them.</summary>
    public void Invalidate(EntityUid mob)
    {
        _active.Remove(mob);
    }

    /// <summary>Walk candidates in priority order, without holding an enumerator across a path request.</summary>
    internal bool NextCandidate(EntityUid mob, MobJobFilter filter, ref int index, out IMobJob job, out string stage)
    {
        var candidates = Active(mob);
        while (index < candidates.Count)
        {
            (job, stage) = candidates[index++];
            if (filter.Matches(job))
                return true;
        }

        job = default!;
        stage = Idle;
        return false;
    }

    /// <summary>Only jobs competing through the same tree branch use priority to interrupt one another.</summary>
    internal bool Outranks(EntityUid mob, HTNPlan current, HTNPlan proposed)
    {
        if (!_walks.TryGetValue(mob, out var walk)
            || !current.BranchTraversalRecord.SequenceEqual(proposed.BranchTraversalRecord))
            return false;

        foreach (var effects in proposed.Effects)
        {
            if (effects != null && effects.TryGetValue(NumobBlackboard.JobGoal, out var name)
                && name is string id && TryGet(id, out var next))
            {
                if (next.Category != walk.Job.Category)
                    return false;

                // A mob that weighs its jobs keeps the one it is on unless the other is clearly better.
                return TryComp<MobDrivesComponent>(mob, out var drives)
                    ? Score(mob, next, drives) > Score(mob, walk.Job, drives) * drives.SwitchMargin
                    : next.Priority > walk.Job.Priority;
            }
        }

        return false;
    }

    /// <summary>Commit a path rejection only if the worker still has the same assignment and goal.</summary>
    internal void CommitFailures(EntityUid mob, List<MobPathFailure> failures)
    {
        foreach (var failed in failures)
        {
            var job = failed.Job;
            if (TerminatingOrDeleted(mob) || job.Revision(mob) != failed.Revision || job.Stage(mob) != failed.Stage
                || !job.Goal(mob, out var goal, out _) || !goal.Equals(failed.Destination)
                || !_errands.MayRetry(mob, failed.RetryKey))
                continue;

            _errands.HoldRetry(mob, failed.RetryKey, failed.Retry);
            NoteFailure(mob, job);
            job.GoalUnreachable(mob, failed.Failure);
            Invalidate(mob);
        }
    }

    /// <summary>The mob's jobs under way, highest priority first, asked of each job at most once a tick.</summary>
    private List<(IMobJob Job, string Stage)> Active(EntityUid mob)
    {
        var tick = _timing.CurTick;
        if (!_active.TryGetValue(mob, out var active))
            _active[mob] = active = new ActiveJobs();
        else if (active.Tick == tick)
            return active.Jobs;

        active.Tick = tick;
        active.Jobs.Clear();
        foreach (var candidate in _byPriority)
        {
            var stage = candidate.Stage(mob);
            // A job its body or gear can't do now is passed over, for its next job or another mob.
            if (stage != Idle && _self.Can(mob, candidate.Requires(mob)))
                active.Jobs.Add((candidate, stage));
        }

        if (active.Jobs.Count > 1 && TryComp<MobDrivesComponent>(mob, out var drives))
            Weigh(mob, active, drives);

        return active.Jobs;
    }

    /// <summary>
    /// Orders a mob's jobs by score, best first. Trees still take a category at a time, so this only orders jobs
    /// within one.
    /// </summary>
    private void Weigh(EntityUid mob, ActiveJobs active, MobDrivesComponent drives)
    {
        _scores.Clear();
        foreach (var (job, _) in active.Jobs)
        {
            _scores[job] = Score(mob, job, drives);
        }

        active.Jobs.Sort(_byScore);
        var top = active.Jobs[0].Job.JobName;
        if (!_numob.Tracing || _tops.TryGetValue(mob, out var last) && last == top)
            return;

        _tops[mob] = top;
        _numob.TraceNote(mob, "drive", $"takes {top} at {_scores[active.Jobs[0].Job]:0.0} over "
            + $"{active.Jobs[1].Job.JobName} at {_scores[active.Jobs[1].Job]:0.0}");
    }

    /// <summary>
    /// What a job is worth to the mob now: its priority, times how pressing it is, the mob's confidence in it and its
    /// preference for it, less for a long walk. With nothing set it is the priority, as for a mob that doesn't weigh.
    /// </summary>
    private float Score(EntityUid mob, IMobJob job, MobDrivesComponent drives)
    {
        var score = job.Priority * MathF.Max(0f, job.Urgency(mob)) * drives.Drives.GetValueOrDefault(job.JobName, 1f);
        if (_failures.TryGetValue((mob, job.JobName), out var failed))
        {
            if (_timing.CurTime >= failed.Until)
                _failures.Remove((mob, job.JobName));
            else
                score /= 1f + drives.FailureWeight * failed.Count;
        }

        if (drives.CostScale > 0f && job.Goal(mob, out var goal, out _)
            && Transform(mob).Coordinates.TryDistance(EntityManager, _transform, goal, out var walk))
            score /= 1f + walk / drives.CostScale;

        return score;
    }

    /// <summary>
    /// Remembers a failed job goal, or work that made no progress, for a while, as the mob's lower confidence in that
    /// job.
    /// </summary>
    public void NoteFailure(EntityUid mob, IMobJob job)
    {
        if (!TryComp<MobDrivesComponent>(mob, out var drives))
            return;

        if (_failures.Count >= FailureCap)
            _failures.Clear();

        var count = _failures.TryGetValue((mob, job.JobName), out var known) && _timing.CurTime < known.Until
            ? known.Count + 1
            : 1;
        _failures[(mob, job.JobName)] = (count, _timing.CurTime + drives.FailureMemory);
    }

    /// <summary>The names of an enum's values, as a job's stages.</summary>
    public static IReadOnlyCollection<string> StagesOf<T>() where T : struct, Enum
    {
        return Enum.GetNames<T>();
    }

    /// <summary>Finished when the step is over, Continuing while the mob stays at it.</summary>
    public static HTNOperatorStatus Until(bool done)
    {
        return done ? HTNOperatorStatus.Finished : HTNOperatorStatus.Continuing;
    }

    /// <summary>
    /// How the mob's plan is ending, from inside its plan shutdown: HTN marks a failed one on the blackboard, and a
    /// finished one has run past its last task.
    /// </summary>
    public MobJobEnd PlanEnd(EntityUid mob, NPCBlackboard blackboard)
    {
        if (blackboard.ContainsKey(NumobBlackboard.PlanFailed))
            return MobJobEnd.Failed;

        return TryComp<HTNComponent>(mob, out var htn) && htn.Plan is { } plan && plan.Index >= plan.Tasks.Count
            ? MobJobEnd.Finished
            : MobJobEnd.Interrupted;
    }

    #region Walk watch

    /// <summary>A job walk started for this assignment; it is dropped if the assignment changes before it ends.</summary>
    public void WalkStarted(EntityUid mob, IMobJob job, int revision, string? stage = null)
    {
        _walks[mob] = (job, revision, stage ?? job.Stage(mob));
        Invalidate(mob);
    }

    /// <summary>Whether the mob's running plan is a walk for this job.</summary>
    public bool IsWalking(EntityUid mob, IMobJob job)
    {
        return _walks.TryGetValue(mob, out var walk) && walk.Job == job
            && walk.Revision == job.Revision(mob) && walk.Stage == job.Stage(mob);
    }

    /// <summary>The mob's job walk ended.</summary>
    public bool WalkEnded(EntityUid mob, IMobJob job, int revision, string stage)
    {
        if (!_walks.TryGetValue(mob, out var walk) || walk != (job, revision, stage))
            return false;

        _walks.Remove(mob);
        Invalidate(mob);
        return true;
    }

    /// <summary>Drops the mob's plan and any plan being made, then has it plan again.</summary>
    public void DropPlan(EntityUid mob, string reason = "numob-debug-interrupt-job", EntityUid? claimant = null)
    {
        if (TerminatingOrDeleted(mob) || !TryComp<HTNComponent>(mob, out var htn))
            return;

        if (htn.Blackboard.ContainsKey(NumobBlackboard.Watch))
            EntityManager.System<NumobDebugSystem>().Interrupted(mob, reason, claimant);

        if (_numob.Tracing)
            _numob.TraceNote(mob, "plan", $"dropped {reason}{(htn.PlanningJob != null ? ", planning cut off" : "")}");

        htn.PlanningToken?.Cancel();
        htn.PlanningToken = null;
        htn.PlanningJob = null;
        if (htn.Plan is { } plan)
        {
            _htn.ShutdownTask(plan.CurrentOperator, htn.Blackboard, HTNOperatorStatus.Failed);
            _htn.ShutdownPlan(htn);
        }

        _htn.Replan(htn);
    }

    private void OnClaimBumped(Entity<HTNComponent> ent, ref MobClaimBumpedEvent args)
    {
        DropPlan(ent, "numob-debug-interrupt-claim", args.By);
    }

    #endregion

    #region Recovery

    /// <summary>How long a worker leaves a target alone after this failure.</summary>
    public static TimeSpan Cooldown(MobJobFailure failure)
    {
        return failure switch
        {
            MobJobFailure.Blocked => BlockedCooldown,
            MobJobFailure.NoPath => NoPathCooldown,
            _ => StalledCooldown,
        };
    }

    /// <summary>The failure a path result means: a partial path is blocked for now, none is no way at all.</summary>
    public static MobJobFailure FailureOf(PathResult result)
    {
        return result == PathResult.PartialPath ? MobJobFailure.Blocked : MobJobFailure.NoPath;
    }

    /// <summary>Has the worker leave a target alone for the failure's cooldown, so its job picks the next candidate.</summary>
    public void Unreachable(EntityUid mob, EntityUid target, MobJobFailure failure)
    {
        _errands.Reject(mob, target, Cooldown(failure), UnreachableKind);
    }

    /// <summary>Whether restraints, fear or surrender keep the mob from routine work.</summary>
    public bool Unsettled(EntityUid mob)
    {
        return _numob.IsRestrained(mob) || _wary.GetActingState(mob) is not MobWaryState.Calm
               || _morale.GetActingState(mob) is MobMoraleState.Flee or MobMoraleState.Surrender;
    }

    /// <summary>Whether the mob gave the target up as out of reach and the cooldown still holds.</summary>
    public bool Avoids(EntityUid mob, EntityUid target)
    {
        return _errands.RejectedFor(mob, target, UnreachableKind);
    }

    /// <summary>
    /// Tracks a worker's walk to a goal for a job and says whether it has stalled: no nearer, by distance or by path
    /// left, for <paramref name="window"/>. A new goal, being <paramref name="working"/> at it or kept off it for a
    /// good reason resets the clock.
    /// </summary>
    public bool Stalled(EntityUid mob, string job, EntityCoordinates goal, TimeSpan window, bool working = false)
    {
        var now = _timing.CurTime;
        var key = (mob, job);
        if (working)
        {
            _progress.Remove(key);
            return false;
        }

        if (!_progress.TryGetValue(key, out var progress))
            _progress[key] = progress = new Progress { Since = now };

        var at = _transform.GetMapCoordinates(mob);
        var to = _transform.ToMapCoordinates(goal);
        var distance = at.MapId == to.MapId ? (to.Position - at.Position).Length() : float.MaxValue;
        var steps = TryComp<NPCSteeringComponent>(mob, out var steering) && SamePlace(steering.Coordinates, goal)
            ? steering.CurrentPath.Count
            : -1;
        var newGoal = progress.Goal is not { } last || !SamePlace(last, goal);
        if (newGoal || progress.Best - distance >= ProgressStep
            || steps >= 0 && progress.Steps >= 0 && steps < progress.Steps)
        {
            progress.Since = now;
            progress.Best = newGoal ? distance : MathF.Min(progress.Best, distance);
        }

        progress.Goal = goal;
        progress.Steps = steps;
        return now - progress.Since >= window;
    }

    /// <summary>Forgets a worker's progress on a job, when the job ends.</summary>
    public void ClearProgress(EntityUid mob, string job)
    {
        _progress.Remove((mob, job));
    }

    /// <summary>Two points on the same parent within half a metre of each other.</summary>
    public static bool SamePlace(EntityCoordinates a, EntityCoordinates b)
    {
        return a.EntityId == b.EntityId && (a.Position - b.Position).LengthSquared() <= 0.25f;
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextWatch)
            return;

        _nextWatch = now + WatchGap;
        _staleMobs.Clear();
        foreach (var (mob, walk) in _walks)
        {
            if (TerminatingOrDeleted(mob) || walk.Job.Revision(mob) != walk.Revision
                || walk.Job.Stage(mob) != walk.Stage)
                _staleMobs.Add(mob);
        }

        foreach (var mob in _staleMobs)
        {
            _walks.Remove(mob);
            Invalidate(mob);
            DropPlan(mob);
        }

        foreach (var mob in _active.Keys)
        {
            if (TerminatingOrDeleted(mob))
                _active.Remove(mob);
        }

        foreach (var mob in _tops.Keys)
        {
            if (TerminatingOrDeleted(mob))
                _tops.Remove(mob);
        }

        foreach (var key in _progress.Keys)
        {
            if (TerminatingOrDeleted(key.Mob))
                _progress.Remove(key);
        }
    }

    private sealed class ActiveJobs
    {
        public GameTick Tick;
        public readonly List<(IMobJob Job, string Stage)> Jobs = new();
    }

    private sealed class Progress
    {
        public EntityCoordinates? Goal;
        public float Best = float.MaxValue;
        public int Steps = -1;
        public TimeSpan Since;
    }
}

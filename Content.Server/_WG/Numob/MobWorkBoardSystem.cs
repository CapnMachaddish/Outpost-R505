using Content.Server._WG.Numob.HTN;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server.Chat.Systems;
using Content.Server.NPC.HTN;
using Content.Server.Nutrition.Components;
using Content.Shared.Chat;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.Nutrition;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// A mob on shifts: the one break scheduler for every numob mob, and, with <see cref="Rounds"/>, a worker the work board
/// sends to due posts on its grid.
/// </summary>
[RegisterComponent]
public sealed partial class MobWorkerComponent : Component
{
    /// <summary>Time on duty between breaks.</summary>
    [DataField]
    public TimeSpan Shift = TimeSpan.FromMinutes(5);

    /// <summary>Up to this much is added to each shift at random, so workers who started together break apart.</summary>
    [DataField]
    public TimeSpan ShiftJitter = TimeSpan.FromMinutes(1);

    /// <summary>The longest a break lasts; the break tree may end it sooner.</summary>
    [DataField]
    public TimeSpan Break = TimeSpan.FromSeconds(45);

    /// <summary>Whether the work board sends this mob to due posts.</summary>
    [DataField]
    public bool Rounds = true;

    /// <summary>Current assignment, if any.</summary>
    [ViewVariables]
    public EntityUid? Post;

    /// <summary>Bumped with each new post, so a plan for an old one can tell.</summary>
    [ViewVariables]
    public int Revision;

    /// <summary>When the current break began; zero off break.</summary>
    [ViewVariables]
    public TimeSpan BreakStarted;

    /// <summary>The tick on which the food system replaces this worker's meal with its wrapper.</summary>
    internal GameTick? ExpectWrapper;

    internal TimeSpan ShiftEnd;
    internal TimeSpan Deadline;
    internal TimeSpan Started;
}

/// <summary>Offers a recurring task to qualified workers, up to <see cref="Workers"/> at a time.</summary>
[RegisterComponent]
public sealed partial class MobWorkPostComponent : Component
{
    /// <summary>Required capability (<see cref="MobCapabilitiesComponent"/>). Empty accepts any worker.</summary>
    [DataField]
    public string Skill = string.Empty;

    /// <summary>The least level of <see cref="Skill"/> a worker needs.</summary>
    [DataField]
    public int Level = 1;

    /// <summary>Higher values take precedence over distance.</summary>
    [DataField]
    public int Priority;

    /// <summary>How many workers may serve the post at once, each a different one.</summary>
    [DataField]
    public int Workers = 1;

    /// <summary>Time spent at the post per visit.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(8);

    /// <summary>Minimum time between completed visits.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(2);

    /// <summary>An emote the worker makes as a visit is done, so the work shows.</summary>
    [DataField]
    public LocId? Emote;

    /// <summary>When the next visit is due.</summary>
    [ViewVariables]
    public TimeSpan Due;

    /// <summary>Visits finished at the post.</summary>
    [ViewVariables]
    public int Completed;

    /// <summary>The worker who finished the last visit.</summary>
    [ViewVariables]
    public EntityUid? LastWorker;
}

/// <summary>Raised on the post when a worker finishes a visit.</summary>
[ByRefEvent]
public readonly record struct MobWorkCompletedEvent(EntityUid Worker);

/// <summary>
/// Raised on a worker before a break starts, and while one runs: a module cancels it when the mob has something better
/// to do, which keeps a break off or calls it off.
/// </summary>
[ByRefEvent]
public record struct MobBreakAttemptEvent(bool Ongoing)
{
    public bool Cancelled;
}

/// <summary>Raised on a worker when its break starts.</summary>
[ByRefEvent]
public readonly record struct MobBreakStartedEvent;

/// <summary>
/// Assigns due posts from the grid's place cache and runs visits through the shared job tree, and keeps every worker's
/// shifts and breaks. A post with no way to it, or none the worker makes progress on, is left alone by that worker for
/// a while (<see cref="MobJobSystem.Unreachable"/>) and the next-best post is assigned at once.
/// </summary>
public sealed partial class MobWorkBoardSystem : EntitySystem, IMobJob
{
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobPlacesSystem _places = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string RoundsJob = "Rounds";
    private static readonly ProtoId<MobPlaceKindPrototype> Workplace = "WGPlaceWork";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(45);

    /// <summary>How long a worker walking to a post may get no nearer before the post is left to another.</summary>
    private static readonly TimeSpan StallTime = TimeSpan.FromSeconds(15);

    private TimeSpan _next;

    string IMobJob.JobName => RoundsJob;
    int IMobJob.Priority => 10;
    IReadOnlyCollection<string> IMobJob.Stages { get; } = new[] { "Visit" };
    string IMobJob.Stage(EntityUid mob) => CompOrNull<MobWorkerComponent>(mob)?.Post != null ? "Visit" : MobJobSystem.Idle;
    int IMobJob.Revision(EntityUid mob) => CompOrNull<MobWorkerComponent>(mob)?.Revision ?? 0;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobWorkerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<FoodComponent, AfterFullyEatenEvent>(OnMealFinished);
        SubscribeLocalEvent<MobWorkerComponent, DidEquipHandEvent>(OnHandEquipped);
        SubscribeLocalEvent<Content.Shared.GameTicking.RoundRestartCleanupEvent>(_ => _next = TimeSpan.Zero);
        SubscribeLocalEvent<MobWorkerComponent, MobStandDownEvent>((Entity<MobWorkerComponent> ent, ref MobStandDownEvent _) => Release(ent));
        SubscribeLocalEvent<MobWorkerComponent, MobTraitsRemovedEvent>((Entity<MobWorkerComponent> ent, ref MobTraitsRemovedEvent _) => Release(ent));
        SubscribeLocalEvent<MobWorkerComponent, PlayerAttachedEvent>((Entity<MobWorkerComponent> ent, ref PlayerAttachedEvent _) => Release(ent));
    }

    private void OnShutdown(Entity<MobWorkerComponent> ent, ref ComponentShutdown args)
    {
        Release(ent);
    }

    /// <summary>FoodSystem deletes the meal and puts its wrapper into a free hand in the same call.</summary>
    private void OnMealFinished(Entity<FoodComponent> food, ref AfterFullyEatenEvent args)
    {
        if (TryComp<MobWorkerComponent>(args.User, out var worker) && TryComp<HTNComponent>(args.User, out var htn)
            && htn.Blackboard.TryGetValue<EntityUid>(NumobBlackboard.Meal, out var meal, EntityManager) && meal == food.Owner)
            worker.ExpectWrapper = _timing.CurTick;
    }

    /// <summary>Keep the new wrapper's identity across interruptions. Other held trash belongs to the worker.</summary>
    private void OnHandEquipped(Entity<MobWorkerComponent> worker, ref DidEquipHandEvent args)
    {
        if (worker.Comp.ExpectWrapper != _timing.CurTick || !TryComp<HTNComponent>(worker, out var htn)
            || !htn.Blackboard.TryGetValue<EntityUid>(NumobBlackboard.Meal, out var meal, EntityManager)
            || !TerminatingOrDeleted(meal) || !EntityManager.System<TagSystem>().HasTag(args.Equipped, "Trash"))
            return;

        worker.Comp.ExpectWrapper = null;
        htn.Blackboard.SetValue(NumobBlackboard.Meal, args.Equipped);
    }

    #region Shifts and breaks

    /// <summary>Whether this worker is on a break.</summary>
    public bool OnBreak(EntityUid mob)
    {
        return TryComp<MobWorkerComponent>(mob, out var worker) && worker.BreakStarted != TimeSpan.Zero;
    }

    /// <summary>Whether a module keeps the worker from a break now; <paramref name="ongoing"/> for one already running.</summary>
    public bool BreakVetoed(EntityUid mob, bool ongoing)
    {
        if (!_mobs.IsAlive(mob) || HasComp<ActorComponent>(mob) || _jobs.Unsettled(mob))
            return true;

        var ev = new MobBreakAttemptEvent(ongoing);
        RaiseLocalEvent(mob, ref ev);
        return ev.Cancelled;
    }

    /// <summary>Starts the worker's break now, dropping any post. False when it is on one or something vetoes it.</summary>
    public bool TryStartBreak(Entity<MobWorkerComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false) || mob.Comp.BreakStarted != TimeSpan.Zero || BreakVetoed(mob, false))
            return false;

        Release((mob, mob.Comp));
        mob.Comp.BreakStarted = _timing.CurTime;
        var ev = new MobBreakStartedEvent();
        RaiseLocalEvent(mob, ref ev);
        return true;
    }

    /// <summary>Marks the worker's break over and starts the next shift, leaving its plan alone. False when on none.</summary>
    public bool FinishBreak(EntityUid mob)
    {
        if (!TryComp<MobWorkerComponent>(mob, out var worker) || worker.BreakStarted == TimeSpan.Zero)
            return false;

        worker.BreakStarted = TimeSpan.Zero;
        worker.ShiftEnd = _timing.CurTime + ShiftLength(worker);
        return true;
    }

    /// <summary>Calls the worker's break off where it stands: a break plan it runs is dropped, which gets it up.</summary>
    public void EndBreak(EntityUid mob)
    {
        if (!FinishBreak(mob) || !TryComp<HTNComponent>(mob, out var htn) || htn.Plan is not { } plan)
            return;

        if (plan.Owns(MobPlanPurpose.Break))
            _jobs.DropPlan(mob, "numob-debug-interrupt-break");
    }

    /// <summary>A shift's length: the base plus a random share of the jitter.</summary>
    private TimeSpan ShiftLength(MobWorkerComponent worker)
    {
        var jitter = Math.Max(0, worker.ShiftJitter.TotalSeconds);
        return worker.Shift + TimeSpan.FromSeconds(_random.NextDouble() * jitter);
    }

    /// <summary>Starts a due break, and ends one that ran its time or that something now calls off.</summary>
    private void TickShift(EntityUid mob, MobWorkerComponent worker, TimeSpan now)
    {
        if (worker.ShiftEnd == TimeSpan.Zero)
            worker.ShiftEnd = now + ShiftLength(worker);

        if (worker.BreakStarted != TimeSpan.Zero)
        {
            if (now >= worker.BreakStarted + worker.Break || BreakVetoed(mob, true))
                EndBreak(mob);
            return;
        }

        if (now >= worker.ShiftEnd && HasComp<ActiveNPCComponent>(mob))
            TryStartBreak((mob, worker));
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + TimeSpan.FromSeconds(2);
        var workers = EntityQueryEnumerator<MobWorkerComponent, TransformComponent>();
        while (workers.MoveNext(out var mob, out var worker, out var xform))
        {
            TickShift(mob, worker, now);
            if (_ai.Dozing(mob))
                continue;

            if (!worker.Rounds || !HasComp<ActiveNPCComponent>(mob) || !_mobs.IsAlive(mob) || OnBreak(mob)
                || HasComp<ActorComponent>(mob) || _jobs.Unsettled(mob)
                || _commands.Kind(mob) != MobCommandKind.None || xform.GridUid is not { } grid)
            {
                Release((mob, worker));
                continue;
            }

            if (worker.Post is { } post)
            {
                if (!Valid(mob, post))
                    Release((mob, worker));
                else if (now >= worker.Deadline || Stalled(mob, worker, post))
                    GiveUp((mob, worker), post, MobJobFailure.Stalled, grid);
                continue;
            }

            if (TryComp<MapGridComponent>(grid, out var mapGrid))
                Assign((mob, worker), (grid, mapGrid), now);
        }
    }

    /// <summary>Whether a worker walking to its post for a while has got no nearer. Not walking is not stalling.</summary>
    private bool Stalled(EntityUid mob, MobWorkerComponent worker, EntityUid post)
    {
        var walking = worker.Started == TimeSpan.Zero && _jobs.IsWalking(mob, this);
        return _jobs.Stalled(mob, RoundsJob, Transform(post).Coordinates, StallTime, working: !walking);
    }

    private bool Valid(EntityUid mob, EntityUid post)
    {
        return !TerminatingOrDeleted(post) && TryComp<MobWorkPostComponent>(post, out var work)
            && TryComp<MobWorkerComponent>(mob, out var worker) && worker.Rounds
            && _capabilities.Has(mob, work.Skill, work.Level)
            && !OnBreak(mob) && _commands.Kind(mob) == MobCommandKind.None
            && Transform(post).Anchored && Transform(post).GridUid == Transform(mob).GridUid
            && !_jobs.Unsettled(mob)
            && _errands.Owns(mob, post, MobClaimPurpose.Workplace, worker.Revision);
    }

    /// <summary>Prefer urgent posts, then the closest available post on this grid that this worker can reach.</summary>
    private void Assign(Entity<MobWorkerComponent> worker, Entity<MapGridComponent> grid, TimeSpan now)
    {
        var origin = _transform.GetWorldPosition(worker);
        var best = float.MaxValue;
        var priority = int.MinValue;
        EntityUid? selected = null;
        foreach (var post in _places.Places(grid, _proto.Index(Workplace)))
        {
            if (!TryComp<MobWorkPostComponent>(post, out var work) || work.Due > now || work.Priority < priority
                || !_capabilities.Has(worker, work.Skill, work.Level)
                || !Transform(post).Anchored || Transform(post).GridUid != grid.Owner
                || _jobs.Avoids(worker, post) || _errands.Occupied(post) >= Math.Max(1, work.Workers)
                || _errands.Rejected(worker, post))
                continue;

            var distance = (origin - _transform.GetWorldPosition(post)).LengthSquared();
            if (work.Priority == priority && distance >= best)
                continue;

            selected = post;
            best = distance;
            priority = work.Priority;
        }

        if (selected is not { } target)
            return;

        var revision = worker.Comp.Revision + 1;
        if (!_errands.TryClaim(worker, target, MobClaimPurpose.Workplace, revision: revision,
                capacity: Math.Max(1, Comp<MobWorkPostComponent>(target).Workers)))
            return;

        worker.Comp.Post = target;
        worker.Comp.Revision = revision;
        _jobs.Invalidate(worker);
        worker.Comp.Deadline = now + Timeout;
        _jobs.ClearProgress(worker, RoundsJob);
    }

    /// <summary>Leaves a post the worker could not reach or work to another, and gives it the next-best one now.</summary>
    private void GiveUp(Entity<MobWorkerComponent> worker, EntityUid post, MobJobFailure failure, EntityUid? grid = null)
    {
        Release(worker);
        _jobs.Unreachable(worker, post, failure);
        grid ??= Transform(worker).GridUid;
        if (grid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var mapGrid) && worker.Comp.Rounds
            && !OnBreak(worker) && _mobs.IsAlive(worker) && HasComp<ActiveNPCComponent>(worker)
            && !HasComp<ActorComponent>(worker) && !_jobs.Unsettled(worker) && _commands.Kind(worker) == MobCommandKind.None)
            Assign(worker, (gridUid, mapGrid), _timing.CurTime);
    }

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = 1.4f;
        goal = EntityCoordinates.Invalid;
        if (CompOrNull<MobWorkerComponent>(mob)?.Post is not { } post || !Valid(mob, post))
            return false;

        goal = Transform(post).Coordinates;
        return true;
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!TryComp<MobWorkerComponent>(mob, out var worker) || worker.Post is not { } post || !Valid(mob, post)
            || !_interaction.InRangeUnobstructed(mob, post, 1.5f))
            return HTNOperatorStatus.Failed;

        var now = _timing.CurTime;
        var work = Comp<MobWorkPostComponent>(post);
        if (worker.Started == TimeSpan.Zero)
        {
            worker.Started = now;
            worker.Deadline = now + work.Duration + Timeout;
        }

        if (now < worker.Started + work.Duration)
            return HTNOperatorStatus.Continuing;

        Complete((mob, worker), (post, work), now);
        return HTNOperatorStatus.Finished;
    }

    /// <summary>A visit done: the post is due again after its interval, the work shows, and the post hears of it.</summary>
    private void Complete(Entity<MobWorkerComponent> worker, Entity<MobWorkPostComponent> post, TimeSpan now)
    {
        post.Comp.Due = now + post.Comp.Interval;
        post.Comp.Completed++;
        post.Comp.LastWorker = worker;
        Release(worker);
        if (post.Comp.Emote is { } emote && _bark.PlayerNear(worker))
            _chat.TrySendInGameICMessage(worker, Loc.GetString(emote), InGameICChatType.Emote, ChatTransmitRange.Normal,
                hideLog: true);

        var ev = new MobWorkCompletedEvent(worker);
        RaiseLocalEvent(post, ref ev);
    }

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        if (!TryComp<MobWorkerComponent>(mob, out var worker) || worker.Post is not { } post)
            return;

        if (end == MobJobEnd.Failed)
            GiveUp((mob, worker), post, MobJobFailure.Blocked);
        else
            Release((mob, worker));
    }

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (TryComp<MobWorkerComponent>(mob, out var worker) && worker.Post is { } post)
            GiveUp((mob, worker), post, failure);
    }

    private void Release(Entity<MobWorkerComponent> worker)
    {
        if (worker.Comp.Post is not { } post)
            return;

        _errands.Release(worker, post, worker.Comp.Revision);
        worker.Comp.Revision++;
        _jobs.Invalidate(worker);
        _jobs.ClearProgress(worker, RoundsJob);
        worker.Comp.Post = null;
        worker.Comp.Started = TimeSpan.Zero;
    }
}

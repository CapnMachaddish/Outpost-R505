using Content.Server.Construction.Components;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Repairable;
using Content.Shared.Tools.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>
/// Batch: when a listed job is done, clicks the next matching thing in reach with the same tool. The click goes through
/// <see cref="SharedInteractionSystem.UserInteraction"/>, so it is checked, paid for and logged as one of the player's own.
/// </summary>
public sealed partial class WGBatchSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGSynthJobSystem _jobs = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;

    private readonly List<Entity<WGBatchRunComponent, WGBatchComponent>> _due = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBatchComponent, WGDoAfterStartedEvent>(OnStarted);
        SubscribeLocalEvent<WGBatchComponent, WGDoAfterEndedEvent>(OnEnded);
        SubscribeLocalEvent<WGBatchComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<WGBatchComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _due.Clear();
        var query = EntityQueryEnumerator<WGBatchRunComponent, WGBatchComponent>();
        while (query.MoveNext(out var uid, out var run, out var batch))
        {
            if (run.Job == null && _timing.CurTime >= run.Next)
                _due.Add((uid, run, batch));
        }

        // A click can start or end a run, so none is made while the query is open.
        foreach (var ent in _due)
            Next(ent);
    }

    private void OnStarted(Entity<WGBatchComponent> ent, ref WGDoAfterStartedEvent args)
    {
        var job = args.Job.Args;
        if (job.Event is WGProgramLoadDoAfterEvent)
            return;

        if (TryComp(ent, out WGBatchRunComponent? run) && run.Clicked != null && run.Clicked == job.Target)
        {
            run.Clicked = null;
            if (WGSynthJobSystem.NameOf(job) == run.Event && _jobs.IsJob(job))
            {
                run.Job = args.Job.Index;
                run.Tries = 0;
                return;
            }

            // The click began something else, which nobody asked for.
            Stop((ent, run));
            _doAfter.Cancel(ent, args.Job.Index);
            return;
        }

        // Whatever the player starts by hand begins a run of its own, or ends the one there is.
        RemComp<WGBatchRunComponent>(ent);
        if (!_jobs.IsJob(job) || job.Target is not { } target || job.Used is not { } used || _hands.GetActiveItem(ent.Owner) != used
            || MetaData(target).EntityPrototype is not { } kind || _combat.IsInCombatMode(ent))
            return;

        run = AddComp<WGBatchRunComponent>(ent);
        run.Used = used;
        run.Kind = kind.ID;
        run.Event = WGSynthJobSystem.NameOf(job);
        run.Condition = ConditionOf(target, run.Event);
        run.At = Transform(ent).Coordinates;
        run.LastSpot = _transform.GetWorldPosition(target);
        run.Job = args.Job.Index;
        run.Seen.Add(target);
    }

    private void OnEnded(Entity<WGBatchComponent> ent, ref WGDoAfterEndedEvent args)
    {
        if (!TryComp(ent, out WGBatchRunComponent? run))
            return;

        // A job that takes no time ends without having begun.
        var instant = run.Clicked != null && run.Clicked == args.Job.Args.Target && WGSynthJobSystem.NameOf(args.Job.Args) == run.Event;
        if (!instant && run.Job != args.Job.Index)
            return;

        if (args.Job.Cancelled)
            Stop((ent, run));
        else if (!args.Job.Args.Event.Repeat) // the same thing needs another go: that is still the same job
            Finished((ent, run, ent.Comp));
    }

    private void Finished(Entity<WGBatchRunComponent, WGBatchComponent> ent)
    {
        ent.Comp1.Job = null;
        ent.Comp1.Clicked = null;
        ent.Comp1.Tries = 0;
        ent.Comp1.Done++;
        ent.Comp1.Next = _timing.CurTime + ent.Comp2.Pause;
        if (ent.Comp1.Done >= ent.Comp2.MaxJobs)
            Stop((ent, ent.Comp1));
    }

    private void OnHit(Entity<WGBatchComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (args.Damage < FixedPoint2.New(ent.Comp.HurtThreshold) || !TryComp(ent, out WGBatchRunComponent? run))
            return;

        // A job that has only been clicked once is an ordinary one, with its own rules for a hit.
        var job = run.Done > 0 ? run.Job : null;
        Stop((ent, run));
        if (job is { } index && _doAfter.IsRunning(ent, index))
            _doAfter.Cancel(ent, index);
    }

    private void OnShutdown(Entity<WGBatchComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemComp<WGBatchRunComponent>(ent);
    }

    /// <summary>Ends the run. A job already begun goes on, but nothing follows it.</summary>
    private void Stop(Entity<WGBatchRunComponent> ent)
    {
        var done = ent.Comp.Done;
        RemComp(ent, ent.Comp);
        if (done > 1)
            _popup.PopupEntity(Loc.GetString("wg-software-batch-done", ("count", done)), ent, ent);
    }

    /// <summary>Clicks the next thing in reach that is just as the first one was.</summary>
    private void Next(Entity<WGBatchRunComponent, WGBatchComponent> ent)
    {
        var (uid, run, batch) = ent;
        if (_ready.Reason(uid) != null || _combat.IsInCombatMode(uid) || TerminatingOrDeleted(run.Used)
            || _hands.GetActiveItem(uid) != run.Used || !_transform.InRange(Transform(uid).Coordinates, run.At, batch.Shift))
        {
            Stop((uid, run));
            return;
        }

        // The last click came to nothing, so the next thing gets its turn.
        run.Clicked = null;
        if (run.Tries++ >= batch.MaxTries || NextTarget((uid, run)) is not { } target)
        {
            Stop((uid, run));
            return;
        }

        run.Clicked = target;
        run.Next = _timing.CurTime + batch.Pause;
        run.LastSpot = _transform.GetWorldPosition(target);
        run.Seen.Add(target);

        // Construction begins its job a tick after the click, so what comes of it is told by the job's own events.
        _interaction.UserInteraction(uid, Transform(target).Coordinates, target);
    }

    /// <summary>The nearest thing to the last one that is in reach and needs the same job.</summary>
    private EntityUid? NextTarget(Entity<WGBatchRunComponent> ent)
    {
        var run = ent.Comp;
        EntityUid? best = null;
        var nearest = float.MaxValue;
        foreach (var uid in _lookup.GetEntitiesInRange(ent, SharedInteractionSystem.InteractionRange, LookupFlags.Uncontained))
        {
            if (run.Seen.Contains(uid) || TerminatingOrDeleted(uid) || MetaData(uid).EntityPrototype?.ID != run.Kind.Id
                || ConditionOf(uid, run.Event) != run.Condition)
                continue;

            var distance = (_transform.GetWorldPosition(uid) - run.LastSpot).LengthSquared();
            if (distance >= nearest || !_interaction.InRangeUnobstructed(ent.Owner, uid))
                continue;

            nearest = distance;
            best = uid;
        }

        return best;
    }

    /// <summary>How far along a thing is. Damage only matters to repairs.</summary>
    private WGBatchCondition ConditionOf(EntityUid uid, string job)
    {
        var build = CompOrNull<ConstructionComponent>(uid);
        return new WGBatchCondition(
            Transform(uid).Anchored,
            CompOrNull<WeldableComponent>(uid)?.IsWelded ?? false,
            job == nameof(RepairFinishedEvent) && CompOrNull<DamageableComponent>(uid)?.TotalDamage > FixedPoint2.Zero,
            build?.Graph ?? string.Empty,
            build?.Node ?? string.Empty,
            build?.StepIndex ?? 0);
    }
}

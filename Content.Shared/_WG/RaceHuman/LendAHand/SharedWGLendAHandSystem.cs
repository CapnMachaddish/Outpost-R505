using Content.Shared._WG.ArmorSpecialization;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._WG.RaceHuman.LendAHand;

/// <summary>Shortens the job being helped with and keeps the helper's hands busy, on both sides so the client predicts it.</summary>
public abstract partial class SharedWGLendAHandSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGJobKindSystem _jobs = default!;
    [Dependency] protected SharedHandsSystem Hands = default!;
    [Dependency] protected SharedInteractionSystem Interaction = default!;

    /// <summary>How far the helper can shift, in tiles.</summary>
    private const float HelperShift = 0.3f;

    /// <summary>Set while checking whether a helper could act if they weren't helping.</summary>
    private bool _checkingHelper;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHelpedComponent, WGDoAfterStartedEvent>(OnJobStarted);
        SubscribeLocalEvent<WGHelpedComponent, WGDoAfterEndedEvent>(OnJobEnded);

        SubscribeLocalEvent<WGHelpingComponent, DoAfterAttemptEvent<WGLendAHandDoAfterEvent>>(OnHoldAttempt);
        SubscribeLocalEvent<WGHelpingComponent, InteractionAttemptEvent>(OnInteractionAttempt);
        SubscribeLocalEvent<WGHelpingComponent, UseAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelpingComponent, AttackAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelpingComponent, PickupAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelpingComponent, DropAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelpingComponent, ThrowAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelpingComponent, StartPullAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGHelpingComponent, ShotAttemptedEvent>(OnShotAttempt);
    }

    /// <summary>What to multiply a job by, given what other bonuses already did to it, so that all of them stay above the floor.</summary>
    public static float GetHelp(float already, float multiplier, float floor)
    {
        if (already <= 0f)
            return 1f;

        // A job already below the floor gains nothing, and loses nothing either.
        return Math.Max(already * multiplier, Math.Min(already, floor)) / already;
    }

    /// <summary>Whether a job can be helped with.</summary>
    public bool CanHelpWith(DoAfterArgs job)
    {
        return job.MultiplyDelay && _jobs.TryGetKind(job, out var kind) && kind.Help;
    }

    /// <summary>Whether the helper is awake, free and has an empty hand, leaving aside that helping keeps them busy.</summary>
    protected bool CanHold(EntityUid helper, EntityUid worker)
    {
        _checkingHelper = true;
        var can = _blocker.CanInteract(helper, worker);
        _checkingHelper = false;
        return can && Hands.TryGetEmptyHand(helper, out _);
    }

    private void OnJobStarted(Entity<WGHelpedComponent> ent, ref WGDoAfterStartedEvent args)
    {
        var job = args.Job.Args;
        if (ent.Comp.Job != null || !CanHelpWith(job))
            return;

        var already = args.Multiplier;
        if (job.Event is SharedToolSystem.ToolDoAfterEvent)
        {
            // Worn gear that speeds up tools has already shortened the job by now.
            var gear = new WGToolSpeedEvent();
            RaiseLocalEvent(ent, ref gear);
            already /= MathF.Max(gear.Multiplier, 0.1f);
        }

        ent.Comp.Applied = GetHelp(already, ent.Comp.Multiplier, ent.Comp.Floor);
        ent.Comp.Job = args.Job.Index;
        Dirty(ent);
        job.Delay *= ent.Comp.Applied;
        OnHelpStarted(ent, job.Delay);
    }

    private void OnJobEnded(Entity<WGHelpedComponent> ent, ref WGDoAfterEndedEvent args)
    {
        if (ent.Comp.Job != args.Job.Index)
            return;

        if (args.Job.Cancelled)
        {
            // Not done yet, so the helper stays for another try.
            ent.Comp.Job = null;
            Dirty(ent);
            OnHelpInterrupted(ent);
            return;
        }

        // The help is for one job, so one that goes round again does so at its own speed.
        var job = args.Job.Args;
        if (job.Event.Repeat)
            job.Delay /= ent.Comp.Applied;

        OnHelpFinished(ent);
    }

    /// <summary>The worker began a job, which takes this long with the help.</summary>
    protected virtual void OnHelpStarted(Entity<WGHelpedComponent> worker, TimeSpan delay)
    {
    }

    /// <summary>The job was cancelled.</summary>
    protected virtual void OnHelpInterrupted(Entity<WGHelpedComponent> worker)
    {
    }

    /// <summary>The job is done.</summary>
    protected virtual void OnHelpFinished(Entity<WGHelpedComponent> worker)
    {
    }

    private void OnHoldAttempt(Entity<WGHelpingComponent> ent, ref DoAfterAttemptEvent<WGLendAHandDoAfterEvent> args)
    {
        var worker = ent.Comp.Worker;
        if (TerminatingOrDeleted(worker) || !CanHold(ent, worker))
            ent.Comp.End = WGHelpEnd.Unable;
        else if (!_transform.InRange(Transform(ent).Coordinates, ent.Comp.At, HelperShift))
            ent.Comp.End = WGHelpEnd.Moved;
        // The worker walks about freely until the job begins, and then the job's own rules decide.
        else if (CompOrNull<WGHelpedComponent>(worker)?.Job == null
                 && !Interaction.InRangeUnobstructed(ent.Owner, worker, ent.Comp.Range))
            ent.Comp.End = WGHelpEnd.Far;
        else
            return;

        args.Cancel();
    }

    private void OnInteractionAttempt(Entity<WGHelpingComponent> ent, ref InteractionAttemptEvent args)
    {
        if (!_checkingHelper)
            args.Cancelled = true;
    }

    private void OnAttempt(Entity<WGHelpingComponent> ent, ref UseAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelpingComponent> ent, ref AttackAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelpingComponent> ent, ref PickupAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelpingComponent> ent, ref DropAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelpingComponent> ent, ref ThrowAttemptEvent args) => args.Cancel();

    private void OnAttempt(Entity<WGHelpingComponent> ent, ref StartPullAttemptEvent args) => args.Cancel();

    private void OnShotAttempt(Entity<WGHelpingComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }
}

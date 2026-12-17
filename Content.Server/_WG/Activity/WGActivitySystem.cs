using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Gravity;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Timing;

namespace Content.Server._WG.Activity;

/// <summary>
/// Measures how hard each tracked body is working. Once a second it samples posture and movement, adds any bursts
/// since the last sample, and smooths the result into <see cref="WGActivityComponent.Level"/>.
/// </summary>
public sealed partial class WGActivitySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private EntityQuery<ActiveDoAfterComponent> _doAfterQuery;
    private EntityQuery<BuckleComponent> _buckleQuery;
    private EntityQuery<InputMoverComponent> _moverQuery;
    private EntityQuery<RelayInputMoverComponent> _relayQuery;
    private EntityQuery<SleepingComponent> _sleepingQuery;

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();

        _doAfterQuery = GetEntityQuery<ActiveDoAfterComponent>();
        _buckleQuery = GetEntityQuery<BuckleComponent>();
        _moverQuery = GetEntityQuery<InputMoverComponent>();
        _relayQuery = GetEntityQuery<RelayInputMoverComponent>();
        _sleepingQuery = GetEntityQuery<SleepingComponent>();

        SubscribeLocalEvent<WGActivityComponent, MeleeAttackEvent>(OnMeleeAttack);
        SubscribeLocalEvent<WGActivityComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<ThrownEvent>(OnThrown);
    }

    /// <summary>Starts measuring a body; a feature that reads the level calls this first.</summary>
    public void Track(EntityUid uid)
    {
        EnsureComp<WGActivityComponent>(uid);
    }

    /// <summary>The body's smoothed activity, 0..1; 0 when it is not tracked.</summary>
    public float GetLevel(EntityUid uid)
    {
        return TryComp(uid, out WGActivityComponent? activity) ? activity.Level : 0f;
    }

    /// <summary>The body's last sample before smoothing, 0..1; 0 when it is not tracked.</summary>
    public float GetInstant(EntityUid uid)
    {
        return TryComp(uid, out WGActivityComponent? activity) ? activity.Instant : 0f;
    }

    /// <summary>
    /// Adds a burst of exertion to the body's next sample, for work this system cannot see. Ignored for an untracked,
    /// critical or dead body.
    /// </summary>
    public void Pulse(EntityUid uid, float amount)
    {
        if (!TryComp(uid, out WGActivityComponent? activity) || _mobState.IsIncapacitated(uid))
            return;

        activity.Pending = WGActivityMath.AddPulse(activity.Pending, amount);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;

        var query = EntityQueryEnumerator<WGActivityComponent>();
        while (query.MoveNext(out var uid, out var activity))
        {
            activity.Instant = WGActivityMath.AddPulse(Sample(uid, activity), activity.Pending);
            activity.Pending = 0f;
            activity.Level = WGActivityMath.Smooth(activity.Level, activity.Instant, seconds, activity.SmoothSeconds);
        }
    }

    /// <summary>The body's posture and movement this second, before bursts.</summary>
    private float Sample(EntityUid uid, WGActivityComponent activity)
    {
        if (_mobState.IsIncapacitated(uid) ||
            _sleepingQuery.HasComp(uid) ||
            _buckleQuery.TryComp(uid, out var buckle) && buckle.Buckled ||
            _standing.IsDown(uid))
        {
            return WGActivityMath.Clamp01(activity.RestSample);
        }

        var moving = false;
        var sprinting = false;
        var weightless = false;
        if (_moverQuery.TryComp(uid, out var mover) && IsMoving(uid, mover))
        {
            moving = true;
            sprinting = mover.Sprinting;
            weightless = _gravity.IsWeightless(uid);
            if (!weightless)
                Exert(uid);
        }

        var sample = WGActivityMath.Movement(moving, sprinting, weightless,
            activity.StillSample, activity.WalkSample, activity.SprintSample, activity.WeightlessFactor);

        if (_doAfterQuery.HasComp(uid))
            sample = WGActivityMath.AddPulse(sample, activity.DoAfterSample);

        return sample;
    }

    /// <summary>A held direction on its own legs: free to move and not steering something else.</summary>
    private bool IsMoving(EntityUid uid, InputMoverComponent mover)
    {
        return mover.CanMove &&
               (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None &&
               !_relayQuery.HasComp(uid);
    }

    private void OnMeleeAttack(Entity<WGActivityComponent> ent, ref MeleeAttackEvent args)
    {
        Pulse(ent, ent.Comp.MeleePulse);
    }

    private void OnThrown(ref ThrownEvent args)
    {
        if (args.User is not { } thrower || !TryComp(thrower, out WGActivityComponent? activity))
            return;

        Pulse(thrower, activity.ThrowPulse);
    }

    private void OnMobStateChanged(Entity<WGActivityComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        ent.Comp.Level = 0f;
        ent.Comp.Instant = 0f;
        ent.Comp.Pending = 0f;
    }
}

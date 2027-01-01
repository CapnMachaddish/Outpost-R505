using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.HTN;
using Content.Shared.Damage;
using Content.Shared.NPC;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Wakes a dormant mob that sees a hostile or is hurt, and sends it home to sleep once quiet. The state steps in this
/// system's update, once per sense interval for each awake mob; the precondition only reads it.
/// </summary>
public sealed partial class MobDormantSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(0.5);
    private const int ReturnShare = 2;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobDormantComponent, DamageChangedEvent>(OnDamageChanged);
    }

    private void OnDamageChanged(Entity<MobDormantComponent> ent, ref DamageChangedEvent args)
    {
        if (_ai.Running && args.DamageIncreased && _ai.TryAttacker(ent.Owner, args.Origin, out _))
            StartWake(ent, MobDormantWake.Hurt);
    }

    /// <summary>Starts waking a dormant mob that hears a loud sound past its wake loudness.</summary>
    public void Heard(EntityUid uid, float loudness)
    {
        if (TryComp<MobDormantComponent>(uid, out var dormant) && dormant.WakeLoudness > 0f
            && loudness >= dormant.WakeLoudness)
            StartWake((uid, dormant), MobDormantWake.Heard);
    }

    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobDormantComponent, ActiveNPCComponent>();
        while (query.MoveNext(out var uid, out var dormant, out _))
        {
            if (now < dormant.NextCheck)
                continue;

            var senses = _senses.Sense(uid);
            dormant.NextCheck = now + _ai.Pace(uid, senses?.SenseInterval ?? DefaultInterval);
            var wasAwake = dormant.Awake;
            var wasReturning = dormant.Returning;
            Evaluate((uid, dormant), senses, now);
            if (senses != null && (dormant.Awake != wasAwake || dormant.Returning != wasReturning))
                _senses.Rethink(uid);
        }
    }

    /// <summary>Whether the mob is dormant, as the last check left it.</summary>
    public bool IsDormant(EntityUid uid)
    {
        return TryComp<MobDormantComponent>(uid, out var dormant) && !dormant.Awake;
    }

    /// <summary>Whether the awake mob is heading back to its leash home before going dormant.</summary>
    public bool IsReturning(EntityUid uid)
    {
        return !IsDormant(uid) && TryComp<MobDormantComponent>(uid, out var dormant) && dormant.Returning;
    }

    /// <summary>Gives up the walk home when no path to it is found.</summary>
    public void NoPath(EntityUid uid)
    {
        if (!TryComp<MobDormantComponent>(uid, out var dormant))
            return;

        dormant.Returning = false;
        dormant.ReturnFailed = true;
    }

    private bool IsAwayFromHome(Entity<MobDormantComponent> ent)
    {
        if (!TryComp<MobLeashComponent>(ent, out var leash) || !leash.Home.IsValid(EntityManager))
            return false;

        var own = _transform.GetMapCoordinates(ent);
        var home = _transform.ToMapCoordinates(leash.Home);
        return home.MapId == own.MapId && (home.Position - own.Position).Length() > ent.Comp.HomeRange;
    }

    /// <summary>Steps the dormant state: wakes after the delay, or after a quiet spell walks home and sleeps.</summary>
    private bool Evaluate(Entity<MobDormantComponent> ent, MobSensesComponent? senses, TimeSpan now)
    {
        var dormant = ent.Comp;

        // A command wakes the mob at once and keeps it from going back to sleep while it lasts.
        if (_commands.Kind(ent) is not (MobCommandKind.None or MobCommandKind.StandDown))
        {
            dormant.Awake = true;
            dormant.QuietSince = now;
            dormant.Returning = false;
            dormant.ReturnFailed = false;
            return false;
        }

        if (dormant.Awake)
        {
            // Anything from a running search up keeps it awake.
            if (senses is { AlertLevel: >= MobAlertLevel.Searching })
            {
                dormant.QuietSince = now;
                dormant.Returning = false;
                dormant.ReturnFailed = false;
                return false;
            }

            if (dormant.ResetAfter <= TimeSpan.Zero || now - dormant.QuietSince < dormant.ResetAfter)
                return false;

            if (!dormant.ReturnFailed && now - dormant.QuietSince < dormant.ResetAfter * ReturnShare
                && IsAwayFromHome(ent))
            {
                dormant.Returning = true;
                return false;
            }

            dormant.Returning = false;
            dormant.ReturnFailed = false;
            dormant.Awake = false;
            dormant.WakeAt = TimeSpan.Zero;
            if (dormant.SleepVision is { } vision && TryComp<HTNComponent>(ent, out var asleep))
                asleep.Blackboard.SetValue(NumobBlackboard.VisionRadius, vision);

            dormant.SleepVision = null;
            return true;
        }

        if (dormant.WakeAt == TimeSpan.Zero && senses is { Hostile: not null, HostileVisible: true })
            StartWake(ent, MobDormantWake.Seen);

        if (dormant.WakeAt == TimeSpan.Zero || now < dormant.WakeAt)
            return true;

        dormant.Awake = true;
        dormant.QuietSince = now;
        // A mob that sees a short way while it sleeps looks as far as its aggro sight once awake.
        if (TryComp<HTNComponent>(ent, out var htn))
        {
            var near = htn.Blackboard.GetValueOrDefault<float>(NumobBlackboard.VisionRadius, EntityManager);
            var far = htn.Blackboard.GetValueOrDefault<float>(NumobBlackboard.AggroVisionRadius, EntityManager);
            if (far > near)
            {
                dormant.SleepVision = near;
                htn.Blackboard.SetValue(NumobBlackboard.VisionRadius, far);
            }
        }

        return false;
    }

    /// <summary>Starts the wake delay and logs why.</summary>
    private void StartWake(Entity<MobDormantComponent> ent, MobDormantWake reason)
    {
        if (ent.Comp.Awake || ent.Comp.WakeAt != TimeSpan.Zero)
            return;

        var xform = Transform(ent);
        var position = _transform.GetMapCoordinates(ent, xform);
        _ai.EnsureHome(ent);
        ent.Comp.WakeAt = _timing.CurTime + ent.Comp.WakeDelay;
        _ai.Log(ent, MobDecisionKind.Dormant, position, (float) reason);
    }
}

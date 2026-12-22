using Content.Shared._NF.Interaction.Components;
using Content.Shared._WG.EnergyShield;
using Content.Shared._WG.Xenobiology.Components;
using Content.Shared._WG.Xenobiology.Systems;
using Content.Shared._WG.Xenonids.Leap;
using Content.Shared._WG.Xenonids.Parasite;
using Content.Shared.Actions;
using Content.Shared.StepTrigger.Components;
using Content.Shared.Teleportation.Components;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Performance;

/// <summary>
/// Clears networked references to deleted entities from components whose generated state would otherwise log an error
/// with a stack trace on every send. Server-side; runs once a second, and over actions every few seconds.
/// </summary>
public sealed partial class WGStaleRefSweepSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SlimeLatchSystem _slimeLatch = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ActionInterval = TimeSpan.FromSeconds(5);

    private TimeSpan _next;
    private TimeSpan _nextActions;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        if (now >= _next)
        {
            _next = now + Interval;
            Sweep(now);
        }

        if (now >= _nextActions)
        {
            _nextActions = now + ActionInterval;
            SweepActions<InstantActionComponent>();
            SweepActions<EntityTargetActionComponent>();
            SweepActions<WorldTargetActionComponent>();
            SweepActions<EntityWorldTargetActionComponent>();
        }
    }

    /// <summary>Runs every sweep at once. Public for tests.</summary>
    public void SweepNow()
    {
        Sweep(_timing.CurTime);
        SweepActions<InstantActionComponent>();
        SweepActions<EntityTargetActionComponent>();
        SweepActions<WorldTargetActionComponent>();
        SweepActions<EntityWorldTargetActionComponent>();
    }

    private void Sweep(TimeSpan now)
    {
        var steps = AllEntityQuery<StepTriggerComponent>();
        while (steps.MoveNext(out var uid, out var step))
        {
            if (step.Colliding.Count == 0 && step.CurrentlySteppedOn.Count == 0)
                continue;

            var changed = step.Colliding.RemoveWhere(Gone) > 0;
            changed |= step.CurrentlySteppedOn.RemoveWhere(Gone) > 0;
            if (changed)
                Dirty(uid, step);
        }

        var links = AllEntityQuery<LinkedEntityComponent>();
        while (links.MoveNext(out var uid, out var link))
        {
            if (link.LinkedEntities.RemoveWhere(Gone) > 0)
                Dirty(uid, link);
        }

        var timeouts = AllEntityQuery<PortalTimeoutComponent>();
        while (timeouts.MoveNext(out var uid, out var timeout))
        {
            if (timeout.EnteredPortal is { } portal && Gone(portal))
            {
                timeout.EnteredPortal = null;
                Dirty(uid, timeout);
            }
        }

        var vehicles = AllEntityQuery<VehicleComponent>();
        while (vehicles.MoveNext(out var uid, out var vehicle))
        {
            var changed = false;
            if (vehicle.Rider is { } rider && Gone(rider))
            {
                vehicle.Rider = null;
                changed = true;
            }

            if (vehicle.LastRider is { } last && Gone(last))
            {
                vehicle.LastRider = null;
                changed = true;
            }

            if (changed)
                Dirty(uid, vehicle);
        }

        var slimes = AllEntityQuery<SlimeComponent>();
        while (slimes.MoveNext(out var uid, out var slime))
        {
            var changed = false;
            if (slime.Tamer is { } tamer && Gone(tamer))
            {
                slime.Tamer = null;
                changed = true;
            }

            if (changed)
                Dirty(uid, slime);

            // Unlatching also lets the slime move again.
            if (slime.LatchedTarget is { } target && Gone(target))
                _slimeLatch.Unlatch((uid, slime));
        }

        var leaps = AllEntityQuery<XenoLeapComponent>();
        while (leaps.MoveNext(out var uid, out var leap))
        {
            if (leap.LastHit is { } hit && Gone(hit))
            {
                leap.LastHit = null;
                Dirty(uid, leap);
            }
        }

        // A parasite whose host is gone before it fell off is free again, instead of attached to nothing and unhurtable.
        var parasites = AllEntityQuery<XenoParasiteComponent>();
        while (parasites.MoveNext(out var uid, out var parasite))
        {
            if (parasite.InfectedVictim is { } victim && Gone(victim))
            {
                parasite.InfectedVictim = null;
                Dirty(uid, parasite);
            }
        }

        var held = AllEntityQuery<HandPlaceholderRemoveableComponent>();
        while (held.MoveNext(out var uid, out var removeable))
        {
            if (removeable.Placeholder.IsValid() && Gone(removeable.Placeholder))
            {
                removeable.Placeholder = EntityUid.Invalid;
                Dirty(uid, removeable);
            }
        }

        // A lockout is only read until it ends; a broken emitter that is gone still holds the others off until then.
        var lockouts = EntityQueryEnumerator<WGEnergyShieldLockoutComponent>();
        while (lockouts.MoveNext(out var uid, out var lockout))
        {
            if (now >= lockout.Until)
            {
                RemCompDeferred(uid, lockout);
                continue;
            }

            if (lockout.Source.IsValid() && Gone(lockout.Source))
            {
                lockout.Source = EntityUid.Invalid;
                Dirty(uid, lockout);
            }
        }
    }

    private void SweepActions<T>() where T : BaseActionComponent
    {
        var actions = AllEntityQuery<T>();
        while (actions.MoveNext(out var uid, out var action))
        {
            var changed = false;
            if (action.EntIcon is { } icon && Gone(icon))
            {
                action.EntIcon = null;
                changed = true;
            }

            if (action.AttachedEntity is { } attached && Gone(attached))
            {
                action.AttachedEntity = null;
                changed = true;
            }

            if (changed)
                Dirty(uid, action);
        }
    }

    private bool Gone(EntityUid uid)
    {
        return !Exists(uid);
    }
}

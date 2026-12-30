using Robust.Shared.Prototypes;
using Content.Server._WG.Numob;
using Content.Server.Interaction;
using Content.Server.NPC.HTN;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Magic.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Fauna;

/// <summary>
/// Fires <see cref="FaunaAbilitiesComponent"/> actions at the HTN target of awake NPCs.
/// </summary>
public sealed partial class FaunaAbilitiesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private InteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FaunaAbilitiesComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<FaunaAbilitiesComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshSpeed);
    }

    private void OnMapInit(Entity<FaunaAbilitiesComponent> ent, ref MapInitEvent args)
    {
        foreach (var ability in ent.Comp.Abilities)
        {
            ability.ActionEnt = _actions.AddAction(ent, ability.Action);
        }
    }

    private void OnRefreshSpeed(Entity<FaunaAbilitiesComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.HoldUntil > _timing.CurTime)
            args.ModifySpeed(0f, 0f);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<FaunaAbilitiesComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.HoldUntil != TimeSpan.Zero && comp.HoldUntil <= now)
            {
                comp.HoldUntil = TimeSpan.Zero;
                _speed.RefreshMovementSpeedModifiers(uid);
            }

            if (!HasComp<ActiveNPCComponent>(uid) || !TryComp<HTNComponent>(uid, out var htn))
                continue;

            if (HasComp<MobPatternComponent>(uid) || now < comp.NextCheck || comp.HoldUntil > now)
                continue;

            comp.NextCheck = now + comp.Interval;

            if (!_mobState.IsAlive(uid) ||
                !htn.Blackboard.TryGetValue<EntityUid>(FaunaHelperSystem.TargetKey, out var target, EntityManager) ||
                TerminatingOrDeleted(target))
            {
                continue;
            }

            TryAbility(uid, target, null);
        }
    }

    /// <summary>Check or perform a particular action through the same gates as automatic selection.</summary>
    public bool TryAbility(EntityUid uid, EntityUid target, EntProtoId? action, bool preview = false)
    {
        var now = _timing.CurTime;
        if (!TryComp<FaunaAbilitiesComponent>(uid, out var comp) || now < comp.HoldUntil
            || !HasComp<ActiveNPCComponent>(uid) || !_mobState.IsAlive(uid) || TerminatingOrDeleted(target))
            return false;

        var targetAlive = _mobState.IsAlive(target);

        var origin = _transform.GetMapCoordinates(uid);
        var targetPos = _transform.GetMapCoordinates(target);
        if (origin.MapId != targetPos.MapId)
            return false;

        var distance = (targetPos.Position - origin.Position).Length();
        bool? inSight = null;

        foreach (var ability in comp.Abilities)
        {
            if (action != null && ability.Action != action)
                continue;

            if (!targetAlive && !ability.Corpses)
                continue;

            if (ability.BelowHealth > 0 && HealthLeft(uid) >= ability.BelowHealth)
                continue;

            if (distance < ability.MinRange || distance > ability.MaxRange)
                continue;

            inSight ??= _interaction.InRangeUnobstructed(uid, target, distance + 0.5f);
            if (inSight == false)
                break;

            if (ability.MinHostiles > 0 && CountHostiles(uid, ability.MaxRange) < ability.MinHostiles)
                continue;

            if (preview)
                return _actions.TryGetActionData(ability.ActionEnt, out var data, false) && _actions.ValidAction(data);

            if (!TryUse(uid, ability, target))
                continue;

            var holdUntil = now + ability.Hold;
            if (action != null)
                holdUntil = ScriptedHoldUntil(uid, holdUntil);

            if (holdUntil > now)
            {
                comp.HoldUntil = holdUntil;
                _speed.RefreshMovementSpeedModifiers(uid);
            }

            return true;
        }

        return false;
    }

    /// <summary>Interrupt pending scripted effects. Already launched effects and cooldowns keep running.</summary>
    public void InterruptPattern(EntityUid uid)
    {
        if (TryComp<FaunaProjectileBurstComponent>(uid, out var burst))
            EntityManager.System<FaunaProjectileBurstSystem>().Cancel((uid, burst));
        if (TryComp<FaunaLineAttackComponent>(uid, out var line))
            EntityManager.System<FaunaLineAttackSystem>().Cancel((uid, line));
        if (TryComp<FaunaChargeComponent>(uid, out var charge) && charge.PendingTarget != null)
            EntityManager.System<FaunaChargeSystem>().CancelWindup((uid, charge));
        if (TryComp<FaunaSlamComponent>(uid, out var slam))
            slam.SlamAt = null;
        if (TryComp<FaunaAbilitiesComponent>(uid, out var abilities) && abilities.HoldUntil != TimeSpan.Zero)
        {
            abilities.HoldUntil = TimeSpan.Zero;
            _speed.RefreshMovementSpeedModifiers(uid);
        }
    }

    /// <summary>A scripted step cannot finish before its own telegraph, even with a shorter configured hold.</summary>
    private TimeSpan ScriptedHoldUntil(EntityUid uid, TimeSpan until)
    {
        if (TryComp<FaunaProjectileBurstComponent>(uid, out var burst) && burst.FireAt is { } fire && fire > until)
            until = fire;
        if (TryComp<FaunaChargeComponent>(uid, out var charge) && charge.PendingTarget != null && charge.ChargeAt > until)
            until = charge.ChargeAt;
        if (TryComp<FaunaSlamComponent>(uid, out var slam) && slam.SlamAt is { } hit && hit > until)
            until = hit;
        if (TryComp<FaunaLineAttackComponent>(uid, out var line) && line.FireAt is { } strike && strike > until)
            until = strike;

        return until;
    }

    /// <summary>Remaining fraction of the damage threshold used by ability and phase checks.</summary>
    public float HealthLeft(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damageable) ||
            !_thresholds.TryGetDeadThreshold(uid, out var dead) ||
            dead <= 0)
            return 1f;

        return 1f - (damageable.TotalDamage / dead.Value).Float();
    }

    private int CountHostiles(EntityUid uid, float range)
    {
        var count = 0;
        foreach (var hostile in _faction.GetNearbyHostiles(uid, range))
        {
            if (_mobState.IsAlive(hostile))
                count++;
        }

        return count;
    }

    private bool TryUse(EntityUid uid, FaunaAbility ability, EntityUid target)
    {
        if (!_actions.TryGetActionData(ability.ActionEnt, out var action, false) || !_actions.ValidAction(action))
            return false;

        var coords = Transform(target).Coordinates;
        BaseActionEvent? ev;
        switch (action)
        {
            case InstantActionComponent instant:
                ev = instant.Event;
                break;
            case EntityTargetActionComponent entityTarget:
                if (entityTarget.Event != null)
                    entityTarget.Event.Target = target;
                ev = entityTarget.Event;
                break;
            case WorldTargetActionComponent worldTarget:
                if (worldTarget.Event != null)
                    worldTarget.Event.Target = coords;
                ev = worldTarget.Event;
                break;
            case EntityWorldTargetActionComponent entityWorldTarget:
                if (entityWorldTarget.Event != null)
                {
                    entityWorldTarget.Event.Entity = target;
                    entityWorldTarget.Event.Coords = coords;
                }
                ev = entityWorldTarget.Event;
                break;
            default:
                return false;
        }

        if (ev == null)
            return false;

        if (ev is ProjectileSpellEvent)
        {
            var attempt = new FaunaShotAttemptEvent(target,
                _transform.GetMapCoordinates(uid),
                _transform.GetMapCoordinates(target));
            RaiseLocalEvent(uid, ref attempt);
            if (attempt.Cancelled)
                return false;
        }

        _actions.PerformAction(uid, null, ability.ActionEnt!.Value, action, ev, _timing.CurTime, false);
        return ev.Handled;
    }
}

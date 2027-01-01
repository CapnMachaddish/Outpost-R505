using Content.Shared.Actions;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Has awake numob mobs use their own player actions by their <see cref="MobPlayerActionsComponent"/> rules: the action
/// the mob holds is validated and performed as a player's request is, so its handler checks plasma, range and the rest
/// as it would for a player.
/// </summary>
public sealed partial class MobPlayerActionsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobPlayerActionsComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var comp, out _, out var ai))
        {
            if (!ai.Live || now < comp.NextCheck)
                continue;

            comp.NextCheck = now + _ai.Pace(uid, comp.CheckInterval);
            if (HasComp<ActorComponent>(uid) || !_mobState.IsAlive(uid))
                continue;

            Think((uid, comp), now);
        }
    }

    private void Think(Entity<MobPlayerActionsComponent> ent, TimeSpan now)
    {
        var senses = _senses.Sense(ent);
        var hostile = senses?.Hostile;
        foreach (var rule in ent.Comp.Rules)
        {
            if (RuleAction(ent, rule) is not { } found)
                continue;

            var holds = Holds(ent, rule, senses, hostile);
            if (rule.Toggle)
            {
                // A stance goes on while the rule holds and comes off once it doesn't.
                if (holds == found.Comp.Toggled || now < rule.Next && holds)
                    continue;
            }
            else if (!holds || now < rule.Next)
            {
                continue;
            }

            var target = rule.When == MobActionWhen.Hostile && hostile is { } h ? h : ent.Owner;
            if (Use(ent, found, target))
            {
                rule.Next = now + rule.Gap;
                return;
            }
        }
    }

    /// <summary>Whether the rule's moment has come.</summary>
    private bool Holds(EntityUid mob, MobActionRule rule, MobSensesComponent? senses, EntityUid? hostile)
    {
        if (hostile is not { } target || TerminatingOrDeleted(target))
            return false;

        switch (rule.When)
        {
            case MobActionWhen.Hostile:
                if (rule.Sight && senses?.HostileVisible != true)
                    return false;

                var from = _transform.GetMapCoordinates(mob);
                var to = _transform.GetMapCoordinates(target);
                if (from.MapId != to.MapId)
                    return false;

                var distance = (to.Position - from.Position).Length();
                return distance >= rule.MinRange && distance <= rule.MaxRange;
            case MobActionWhen.Hurt:
                return _ai.Hurt(mob) >= rule.HurtAbove;
            default:
                return false;
        }
    }

    /// <summary>Whether the mob holds an action spawned from the prototype.</summary>
    public bool HasAction(EntityUid mob, EntProtoId proto)
    {
        return FindAction(mob, proto) != null;
    }

    /// <summary>The mob's own action spawned from the prototype, if it holds one.</summary>
    private (EntityUid Id, BaseActionComponent Comp)? FindAction(EntityUid mob, EntProtoId proto)
    {
        foreach (var (id, comp) in _actions.GetActions(mob))
        {
            if (MetaData(id).EntityPrototype?.ID == proto.Id)
                return (id, comp);
        }

        return null;
    }

    /// <summary>The rule's action: the one found last time while the mob still holds it, else found again.</summary>
    private (EntityUid Id, BaseActionComponent Comp)? RuleAction(EntityUid mob, MobActionRule rule)
    {
        if (rule.Found is { } cached
            && !TerminatingOrDeleted(cached)
            && _actions.TryGetActionData(cached, out var comp, false)
            && comp.AttachedEntity == mob
            && MetaData(cached).EntityPrototype?.ID == rule.Action.Id)
            return (cached, comp);

        var found = FindAction(mob, rule.Action);
        rule.Found = found?.Id;
        return found;
    }

    /// <summary>Uses the action as a player's request would, at the target. True when its handler took it.</summary>
    public bool Use(EntityUid mob, (EntityUid Id, BaseActionComponent Comp) action, EntityUid target)
    {
        var (id, comp) = action;
        if (!_actions.ValidAction(comp))
            return false;

        var coords = Transform(target).Coordinates;
        BaseActionEvent? ev;
        switch (comp)
        {
            case InstantActionComponent instant:
                ev = instant.Event;
                break;
            case EntityTargetActionComponent entityTarget:
                if (entityTarget.Event == null || !_actions.ValidateEntityTarget(mob, target, (id, entityTarget)))
                    return false;

                entityTarget.Event.Target = target;
                ev = entityTarget.Event;
                break;
            case WorldTargetActionComponent worldTarget:
                return UseWorld(mob, id, worldTarget, coords);
            case EntityWorldTargetActionComponent entityWorld:
                if (entityWorld.Event == null
                    || !_actions.ValidateEntityWorldTarget(mob, target, coords, (id, entityWorld)))
                    return false;

                entityWorld.Event.Entity = target;
                entityWorld.Event.Coords = coords;
                ev = entityWorld.Event;
                break;
            default:
                return false;
        }

        if (ev == null)
            return false;

        ev.Handled = false;
        _actions.PerformAction(mob, null, id, comp, ev, _timing.CurTime, false);
        return ev.Handled;
    }

    /// <summary>Uses the mob's own action of the prototype at a spot, as a player's request would.</summary>
    public bool UseAt(EntityUid mob, EntProtoId proto, EntityCoordinates coords)
    {
        return FindAction(mob, proto) is { } found && found.Comp is WorldTargetActionComponent worldTarget
            && _actions.ValidAction(worldTarget)
            && UseWorld(mob, found.Id, worldTarget, coords);
    }

    /// <summary>Uses a valid world-target action at the spot. True when its handler took it.</summary>
    private bool UseWorld(EntityUid mob, EntityUid id, WorldTargetActionComponent worldTarget, EntityCoordinates coords)
    {
        if (worldTarget.Event == null || !_actions.ValidateWorldTarget(mob, coords, (id, worldTarget)))
            return false;

        worldTarget.Event.Target = coords;
        worldTarget.Event.Handled = false;
        _actions.PerformAction(mob, null, id, worldTarget, worldTarget.Event, _timing.CurTime, false);
        return worldTarget.Event.Handled;
    }

    /// <summary>Uses the mob's own action of the prototype, at a target or on itself.</summary>
    public bool Use(EntityUid mob, EntProtoId proto, EntityUid? target = null)
    {
        return FindAction(mob, proto) is { } found && Use(mob, found, target ?? mob);
    }
}

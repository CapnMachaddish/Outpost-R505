using Content.Server.NPC.HTN;
using Content.Server._WG.Vehicles.Npc;
using Content.Shared.Mech.Components;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Construction.Nest;
using Content.Shared._WG.Xenonids.Crest;
using Content.Shared._WG.Xenonids.Wild;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>Lets active wild guards use the actions of their caste on their current HTN target.</summary>
public sealed partial class WGXenoTacticsSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan _nextThink;
    private readonly Dictionary<EntityUid, TimeSpan> _ready = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGXenoWildComponent, EntityTerminatingEvent>(OnRemoved);
    }

    private void OnRemoved(Entity<WGXenoWildComponent> entity, ref EntityTerminatingEvent args)
    {
        _ready.Remove(entity.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextThink)
            return;
        _nextThink = now + TimeSpan.FromSeconds(0.5);

        var query = EntityQueryEnumerator<WGXenoWildComponent, ActiveNPCComponent, HTNComponent, XenoComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var htn, out var xeno))
        {
            if (htn.Blackboard.TryGetValue<EntityUid>("Target", out var target, EntityManager))
                TryUseTactic((uid, xeno), target);
        }
    }

    /// <summary>Apply normal action restrictions to a wild guard and throttle only accepted actions.</summary>
    public bool TryUseTactic(Entity<XenoComponent> guard, EntityUid target)
    {
        var uid = guard.Owner;
        var now = _timing.CurTime;
        if (TryComp<MechPilotComponent>(target, out var pilot))
            target = pilot.Mech;
        var chassis = HasComp<MechComponent>(target) || HasComp<WGOccupiedVehicleComponent>(target);
        var range = guard.Comp.Role.Id == "CMXenoBoiler" ? 10f : 6f;
        if (!HasComp<WGXenoWildComponent>(uid) || HasComp<ActorComponent>(uid) ||
            !_mobs.IsAlive(uid) || _ready.GetValueOrDefault(uid) > now ||
            !Exists(target) || HasComp<XenoNestedComponent>(target) || HasComp<XenoComponent>(target) ||
            !chassis && !_mobs.IsAlive(target) || !_interaction.InRangeUnobstructed(uid, target, range))
            return false;

        var distance = (_transform.GetWorldPosition(uid) - _transform.GetWorldPosition(target)).Length();
        var id = ChooseAbility(guard.Comp.Role.Id, distance);
        if (chassis && id is not ("ActionXenoSpit" or "ActionXenoSpitPraetorian" or "WGActionAcidBarrage"
            or "ActionXenoBombard" or "ActionXenoSprayAcidBoiler"))
            return false;
        var abilities = guard.Comp.Actions;
        if (id == null || !abilities.TryGetValue(id, out var actionId) ||
            !_actions.TryGetActionData(actionId, out var action) || !_actions.ValidAction(action) ||
            action.CheckConsciousness && !_blocker.CanConsciouslyPerformAction(uid))
            return false;

        var coords = Transform(target).Coordinates;
        switch (action)
        {
            case EntityWorldTargetActionComponent { Event: { } shot } both:
                if (!_actions.ValidateEntityWorldTarget(uid, target, coords, (actionId, both)))
                    return false;
                shot.Entity = target;
                shot.Coords = coords;
                break;
            case WorldTargetActionComponent { Event: { } leap } world:
                if (!_actions.ValidateWorldTarget(uid, coords, (actionId, world)))
                    return false;
                leap.Target = coords;
                break;
            case EntityTargetActionComponent { Event: { } strike } entity:
                if (!_actions.ValidateEntityTarget(uid, target, (actionId, entity)))
                    return false;
                strike.Target = target;
                break;
            case InstantActionComponent when TryComp<XenoCrestComponent>(uid, out var crest) && !crest.Lowered:
                if (action.CheckCanInteract && !_blocker.CanInteract(uid, null))
                    return false;
                break;
            default:
                return false;
        }

        var ev = action.BaseEvent;
        _actions.PerformAction(uid, null, actionId, action, ev, now, false);
        if (ev?.Handled != true)
            return false;

        _ready[uid] = now + TimeSpan.FromSeconds(7);
        return true;
    }

    /// <summary>Keep crowd control and ranged attacks out of point-blank melee.</summary>
    public static string? ChooseAbility(string role, float range)
    {
        return role switch
        {
            "CMXenoRunner" when range is >= 3 and <= 5 => "ActionXenoLeap",
            "CMXenoSpitter" when range >= 2 => "ActionXenoSpit",
            "CMXenoPraetorian" when range >= 2 => "ActionXenoSpitPraetorian",
            "CMXenoDefender" when range >= 2 => "ActionXenoToggleCrest",
            "CMXenoWarrior" when range <= 1.4f => "ActionXenoPunch",
            "CMXenoBoiler" when range is >= 4 and <= 10 => "ActionXenoBombard",
            "CMXenoBoiler" when range is >= 1.5f and < 4 => "ActionXenoSprayAcidBoiler",
            "RMCXenoDespoiler" when range >= 4 => "WGActionAcidBarrage",
            _ => null,
        };
    }
}

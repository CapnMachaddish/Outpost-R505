using Content.Shared._WG.Liquids;
using Content.Shared.Actions;
using Content.Shared.Movement.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Liquids;

/// <summary>Retain one action in this swimmer's action container between visits to water.</summary>
[RegisterComponent]
public sealed partial class WGSwimmerActionComponent : Component
{
    /// <summary>The same slot changes direction on crossing the surface.</summary>
    public EntityUid? Action;

    /// <summary>Last depth in the tooltip, or zero at the surface.</summary>
    public float? Depth;
}

public sealed partial class WGOceanSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    private static readonly EntProtoId SwimAction = "WGActionSwim";
    private HashSet<EntityUid> _changedSwimmers = new();
    private HashSet<EntityUid> _checkingSwimmers = new();

    private void InitializeSwimAction()
    {
        SubscribeLocalEvent<ActionsComponent, PlayerAttachedEvent>(OnSwimAttached);
        SubscribeLocalEvent<ActorComponent, MoveEvent>(OnSwimMove);
        SubscribeLocalEvent<ActorComponent, WGLiquidContactEvent>(OnSwimContact);
        SubscribeLocalEvent<WGSwimmerActionComponent, WGSwimActionEvent>(OnSwimAction);
    }

    private void OnSwimAttached(Entity<ActionsComponent> ent, ref PlayerAttachedEvent args)
    {
        _changedSwimmers.Add(ent);
    }

    private void OnSwimContact(Entity<ActorComponent> ent, ref WGLiquidContactEvent args)
    {
        _changedSwimmers.Add(ent);
    }

    /// <summary>Seabed tiles have no surface contact. Check their depth when the swimmer changes cells.</summary>
    private void OnSwimMove(Entity<ActorComponent> ent, ref MoveEvent args)
    {
        if (args.OldPosition.EntityId != args.NewPosition.EntityId ||
            args.OldPosition.Position.Floored() != args.NewPosition.Position.Floored() &&
            HasComp<WGSwimBelowComponent>(args.Component.GridUid))
            _changedSwimmers.Add(ent);
    }

    private void UpdateSwimActions()
    {
        if (_changedSwimmers.Count == 0)
            return;

        // Crossing changes parents and queues a fresh movement notification.
        (_checkingSwimmers, _changedSwimmers) = (_changedSwimmers, _checkingSwimmers);
        foreach (var uid in _checkingSwimmers)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<ActorComponent>(uid))
                continue;
            RefreshSwimAction(uid);
        }
        _checkingSwimmers.Clear();
    }

    /// <summary>Grant a native action only where the swimmer can change levels.</summary>
    private void RefreshSwimAction(EntityUid uid)
    {
        var xform = Transform(uid);
        var state = CompOrNull<WGSwimmerActionComponent>(uid);
        if (xform.GridUid is not { } grid || grid != xform.ParentUid ||
            !TryComp<WGOceanLayerComponent>(grid, out var sea) || !HasComp<InputMoverComponent>(uid) ||
            !TrySwimDepth(uid, sea.Submerged, out var depth))
        {
            if (state?.Action is { } old && TryComp<InstantActionComponent>(old, out var previous) &&
                previous.AttachedEntity == uid)
                _actions.RemoveAction(uid, old, action: previous);
            return;
        }

        state ??= EnsureComp<WGSwimmerActionComponent>(uid);
        if (!TryComp<InstantActionComponent>(state.Action, out var current) || current.AttachedEntity != uid)
        {
            if (!_actions.AddAction(uid, ref state.Action, SwimAction))
                return;
            state.Depth = null;
        }

        if (!sea.Submerged)
            depth = 0f;
        var action = state.Action!.Value;
        if (state.Depth == depth && current?.Toggled == sea.Submerged)
            return;
        state.Depth = depth;
        _actions.SetToggled(action, sea.Submerged);
        _meta.SetEntityName(action, Loc.GetString(sea.Submerged ? "wg-liquids-surface-verb" : "wg-liquids-dive"));
        _meta.SetEntityDescription(action, Loc.GetString(!sea.Submerged ? "wg-liquids-dive-help" :
            depth > 0f ? "wg-liquids-rise-help" : "wg-liquids-under-land", ("depth", depth)));
    }

    private void OnSwimAction(Entity<WGSwimmerActionComponent> ent, ref WGSwimActionEvent args)
    {
        if (args.Handled || args.Performer != ent.Owner || args.Action.Owner != ent.Comp.Action ||
            !TryComp<WGOceanLayerComponent>(Transform(ent).GridUid, out var sea) ||
            args.Action.Comp.Toggled != sea.Submerged)
            return;

        if (!BeginCross(ent, sea.Submerged))
        {
            _popup.PopupEntity(Loc.GetString("wg-liquids-blocked"), ent.Owner, ent.Owner);
            return;
        }

        args.Handled = true;
    }
}

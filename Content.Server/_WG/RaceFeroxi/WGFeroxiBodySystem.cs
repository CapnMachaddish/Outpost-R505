using Content.Server.Actions;
using Content.Server.Nutrition.Components;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceFeroxi;

/// <summary>What a shark's abilities all ask of its body: whether it can act, whether its mouth is free, and what water it is in.</summary>
public sealed partial class WGFeroxiBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGLiquidSystem _water = default!;

    private static readonly string[] CoveringSlots = { "mask", "head" };

    /// <summary>Why the body can do nothing now, or null if it can: awake, up, unbound and out in the open.</summary>
    public LocId? Refusal(EntityUid uid)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-feroxi-cuffed";

        if (!_mobState.IsAlive(uid) || !_blocker.CanInteract(uid, null) || _standing.IsDown(uid)
            || HasComp<SleepingComponent>(uid) || HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
            || HasComp<WolfmedDownedComponent>(uid) || _container.IsEntityInContainer(uid))
            return "wg-feroxi-cant";

        return null;
    }

    /// <summary>As <see cref="Refusal"/>, for what needs the teeth or the tongue too.</summary>
    public LocId? MouthRefusal(EntityUid uid)
    {
        if (Refusal(uid) is { } refusal)
            return refusal;

        foreach (var slot in CoveringSlots)
        {
            if (_inventory.TryGetSlotEntity(uid, slot, out var worn) && TryComp<IngestionBlockerComponent>(worn, out var blocker) && blocker.Enabled)
                return "wg-feroxi-mouth-covered";
        }

        return null;
    }

    /// <summary>A line only the body's own player sees.</summary>
    public void Tell(EntityUid uid, LocId text, PopupType type = PopupType.Small)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid, type);
    }

    /// <summary>Whether the body swims in deep water of any kind, at the surface or below it. A flooded deck doesn't count.</summary>
    public bool InDeepWater(EntityUid uid)
    {
        return _water.OpenSea(Transform(uid)) || _water.Contact(uid) is { Flood: false, Depth: >= WGSwimming.MinimumDepth };
    }

    /// <summary>Whether the body swims in the open sea and not in a pool.</summary>
    public bool InSea(EntityUid uid)
    {
        return _water.OpenSea(Transform(uid)) || _water.Contact(uid) is { Infinite: true, Flood: false, Depth: >= WGSwimming.MinimumDepth };
    }

    /// <summary>Puts an action on the bar or takes it off. It keeps its wait while it is off.</summary>
    public void ShowAction(EntityUid uid, ref EntityUid? action, EntProtoId proto, bool show)
    {
        var shown = TryComp<InstantActionComponent>(action, out var current) && current.AttachedEntity == uid;
        if (shown == show)
            return;

        if (show)
            _actions.AddAction(uid, ref action, proto);
        else
            _actions.RemoveAction(uid, action, action: current);
    }
}

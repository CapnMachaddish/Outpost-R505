using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;

namespace Content.Server._WG.RaceVox;

/// <summary>Whether a Vox's body is free to do what a Vox does with its hands: awake, up, unbound and out in the open.</summary>
public sealed partial class WGVoxBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Whether it can act now, telling it why not. <paramref name="freeHand"/> also wants an empty hand.</summary>
    public bool CanAct(EntityUid uid, bool freeHand = false)
    {
        if ((Refusal(uid) ?? (freeHand && !HasFreeHand(uid) ? "wg-vox-no-hand" : null)) is not { } refusal)
            return true;

        Tell(uid, refusal);
        return false;
    }

    /// <summary>A line only the body's own player sees.</summary>
    public void Tell(EntityUid uid, LocId text, PopupType type = PopupType.Small)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid, type);
    }

    private string? Refusal(EntityUid uid)
    {
        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-vox-cuffed";

        if (!_mobState.IsAlive(uid) || !_blocker.CanInteract(uid, null) || _standing.IsDown(uid)
            || HasComp<SleepingComponent>(uid) || HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
            || HasComp<WolfmedDownedComponent>(uid) || _container.IsEntityInContainer(uid))
            return "wg-vox-cant";

        return null;
    }

    private bool HasFreeHand(EntityUid uid)
    {
        return TryComp<HandsComponent>(uid, out var hands) && _hands.TryGetEmptyHand(uid, out _, hands);
    }
}

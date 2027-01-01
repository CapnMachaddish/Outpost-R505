using Content.Shared._WG.HelmLink;
using Content.Shared.Administration;
using Content.Shared.Movement.Components;
using Content.Shared.Stunnable;

namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    /// <summary>
    /// Whether what a mover relays to may move. That follows the mover, except for the view of someone plugged into a helm: the
    /// seat that holds their body doesn't hold the view, and only what stops their mind does.
    /// </summary>
    private bool WgRelayCanMove(EntityUid uid, InputMoverComponent mover, EntityUid target)
    {
        if (mover.CanMove || !TryComp<WGHelmLinkComponent>(uid, out var link) || link.Eye != target)
            return mover.CanMove;

        return _blocker.CanConsciouslyPerformAction(uid) && !HasComp<StunnedComponent>(uid) && !HasComp<AdminFrozenComponent>(uid);
    }
}

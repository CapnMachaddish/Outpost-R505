using Content.Shared._WG.Traits;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Stunnable;

namespace Content.Shared.Interaction;

public sealed partial class InteractionPopupSystem
{
    /// <summary>Shows a character's own lines for a pat. False for one without a touch trait, who keeps its species' lines.</summary>
    private bool WgTouch(EntityUid uid, InteractionPopupComponent component, EntityUid user)
    {
        // Someone on the floor is being helped up, which the usual pat does.
        if (!TryComp<WGTouchComponent>(uid, out var touch) || touch.Averse && HasComp<KnockedDownComponent>(uid))
            return false;

        var target = Identity.Entity(uid, EntityManager);
        var userMessage = Loc.GetString(touch.UserMessage, ("target", target));
        var othersMessage = Loc.GetString(touch.OthersMessage, ("user", Identity.Entity(user, EntityManager)), ("target", target));
        _popupSystem.PopupPredicted(userMessage, othersMessage, uid, user);
        if (touch.Averse)
            return true;

        _audio.PlayPredicted(component.InteractSuccessSound, uid, user);
        var ev = new InteractionSuccessEvent(user);
        RaiseLocalEvent(uid, ref ev);
        return true;
    }
}

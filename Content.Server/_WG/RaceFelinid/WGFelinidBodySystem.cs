using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceFelinid;

/// <summary>Whether a Felinid's body is free to do what a Felinid does.</summary>
public sealed partial class WGFelinidBodySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>
    /// Whether it is awake, uncuffed and up, telling it why not if asked to. <paramref name="lying"/> lets it lie down by
    /// choice, but not after a knockdown.
    /// </summary>
    public bool CanAct(EntityUid uid, bool popup = true, bool lying = false)
    {
        if (Refusal(uid, lying) is not { } refusal)
            return true;

        if (popup)
            _popup.PopupEntity(Loc.GetString(refusal), uid, uid);
        return false;
    }

    private string? Refusal(EntityUid uid, bool lying)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-felinid-refuse-out";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-felinid-refuse-cuffed";

        // Sleep would clear these early.
        if (HasComp<KnockedDownComponent>(uid) || HasComp<StunnedComponent>(uid))
            return "wg-felinid-refuse-knocked";

        return !lying && _standing.IsDown(uid) ? "wg-felinid-refuse-down" : null;
    }
}

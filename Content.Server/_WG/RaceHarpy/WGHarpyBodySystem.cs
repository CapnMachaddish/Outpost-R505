using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceHarpy;

/// <summary>Whether a Harpy's body is free to do what a Harpy does.</summary>
public sealed partial class WGHarpyBodySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Whether it is awake, uncuffed and on its feet or wings. Tells it why not, unless asked to be quiet.</summary>
    public bool CanAct(EntityUid uid, bool popup = true)
    {
        if (Refusal(uid) is not { } refusal)
            return true;

        if (popup)
            Tell(uid, refusal);
        return false;
    }

    /// <summary>A refusal or a notice only the Harpy itself sees.</summary>
    public void Tell(EntityUid uid, LocId text)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid);
    }

    private LocId? Refusal(EntityUid uid)
    {
        if (!_mobState.IsAlive(uid) || HasComp<SleepingComponent>(uid))
            return "wg-harpy-refuse-out";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-harpy-refuse-cuffed";

        if (_standing.IsDown(uid) || HasComp<KnockedDownComponent>(uid) || HasComp<StunnedComponent>(uid))
            return "wg-harpy-refuse-down";

        return null;
    }
}
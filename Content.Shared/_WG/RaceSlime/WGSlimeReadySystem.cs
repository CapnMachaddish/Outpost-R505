using Content.Shared._Goobstation.ChronoLegionnaire.Components;
using Content.Shared._Starlight.Actions.Stasis;
using Content.Shared._WG.Stealth;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;

namespace Content.Shared._WG.RaceSlime;

/// <summary>What keeps a slime from using any of its body's abilities, and says so.</summary>
public sealed partial class WGSlimeReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    /// <summary>Whether the body can't act now, with a popup that says why. Server only.</summary>
    public bool Refuses(EntityUid uid)
    {
        if (Reason(uid) is not { } reason)
            return false;

        Tell(uid, reason);
        return true;
    }

    /// <summary>
    /// As <see cref="Refuses"/>, for what everyone near is told about: a cloaked body would give itself away. Server only.
    /// </summary>
    public bool RefusesInSight(EntityUid uid)
    {
        if (Refuses(uid))
            return true;

        if (!_cloaks.IsCloaked(uid))
            return false;

        Tell(uid, "wg-slime-refuse-cloaked");
        return true;
    }

    /// <summary>Whether a look at the body may tell what only its own flesh shows. A cloaked one shows nothing.</summary>
    public bool ShowsBody(EntityUid uid, EntityUid examiner) => uid == examiner || !_cloaks.IsCloaked(uid);

    /// <summary>Whether the body could use an ability now, without telling anyone.</summary>
    public bool CanAct(EntityUid uid) => Reason(uid) == null;

    /// <summary>A refusal or a notice only the slime itself sees. Server only.</summary>
    public void Tell(EntityUid uid, LocId text)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid);
    }

    private LocId? Reason(EntityUid uid)
    {
        if (HasComp<AdminFrozenComponent>(uid) || HasComp<StasisFrozenComponent>(uid) || HasComp<InsideStasisComponent>(uid))
            return "wg-slime-refuse-frozen";

        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-slime-refuse-out";

        if (HasComp<StunnedComponent>(uid))
            return "wg-slime-refuse-stunned";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-slime-refuse-cuffed";

        if (HasComp<WolfmedDownedComponent>(uid))
            return "wg-slime-refuse-downed";

        return null;
    }
}

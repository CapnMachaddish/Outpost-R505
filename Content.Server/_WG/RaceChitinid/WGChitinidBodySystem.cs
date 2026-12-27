using Content.Shared._WG.Stealth;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceChitinid;

/// <summary>Whether a Chitinid's body is free to do what a Chitinid does, and why not.</summary>
public sealed partial class WGChitinidBodySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;

    /// <summary>Whether it is awake, uncuffed and on its feet, telling it why not.</summary>
    public bool CanAct(EntityUid uid)
    {
        if (Refusal(uid) is not { } refusal)
            return true;

        Tell(uid, Loc.GetString(refusal));
        return false;
    }

    /// <summary>A line only this body's player sees.</summary>
    public void Tell(EntityUid uid, string text)
    {
        _popup.PopupEntity(text, uid, uid);
    }

    /// <summary>
    /// A line over this body for others with it in sight, and for nobody while it is cloaked. It is sent to them alone:
    /// a client behind a wall would learn who stands on the other side.
    /// </summary>
    public void Show(EntityUid uid, string text)
    {
        if (_cloaks.IsCloaked(uid))
            return;

        var onlookers = Filter.PvsExcept(uid).RemoveWhereAttachedEntity(other => !_examine.InRangeUnOccluded(other, uid));
        _popup.PopupEntity(text, uid, onlookers, true);
    }

    private string? Refusal(EntityUid uid)
    {
        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-chitinid-refuse-out";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-chitinid-refuse-cuffed";

        if (_standing.IsDown(uid))
            return "wg-chitinid-refuse-down";

        return _blocker.CanInteract(uid, null) ? null : "wg-chitinid-refuse-now";
    }
}

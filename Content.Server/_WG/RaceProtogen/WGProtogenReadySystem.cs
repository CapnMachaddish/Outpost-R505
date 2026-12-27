using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceProtogen;

/// <summary>What keeps a Protogen from using what only it can do, or anyone from changing a visor, with the reason.</summary>
public sealed partial class WGProtogenReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Whether the body can't act now, with a popup that says why.</summary>
    public bool Refuses(EntityUid uid)
    {
        if (Reason(uid) is not { } reason)
            return false;

        Tell(uid, reason);
        return true;
    }

    /// <summary>A refusal or a notice only the body itself sees.</summary>
    public void Tell(EntityUid uid, LocId text, params (string, object)[] args)
    {
        _popup.PopupEntity(Loc.GetString(text, args), uid, uid);
    }

    private LocId? Reason(EntityUid uid)
    {
        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-protogen-refuse-out";

        if (HasComp<StunnedComponent>(uid) || HasComp<WolfmedDownedComponent>(uid))
            return "wg-protogen-refuse-down";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-protogen-refuse-cuffed";

        return null;
    }
}

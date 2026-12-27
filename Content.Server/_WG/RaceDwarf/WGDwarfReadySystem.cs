using Content.Shared._Goobstation.ChronoLegionnaire.Components;
using Content.Shared._Starlight.Actions.Stasis;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceDwarf;

/// <summary>What keeps a dwarf from using any of its abilities, and says so.</summary>
public sealed partial class WGDwarfReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    /// <summary>Whether the body can't act now, with a popup that says why.</summary>
    public bool Refuses(EntityUid uid)
    {
        if (Reason(uid) is not { } reason)
            return false;

        Tell(uid, reason);
        return true;
    }

    /// <summary>Whether the body could work now, without telling anyone.</summary>
    public bool CanAct(EntityUid uid)
    {
        return Reason(uid) == null;
    }

    /// <summary>A refusal or a notice only the dwarf itself sees.</summary>
    public void Tell(EntityUid uid, LocId text)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid);
    }

    private LocId? Reason(EntityUid uid)
    {
        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-dwarf-refuse-out";

        if (HasComp<AdminFrozenComponent>(uid) || HasComp<StasisFrozenComponent>(uid) || HasComp<InsideStasisComponent>(uid)
            || HasComp<StunnedComponent>(uid))
            return "wg-dwarf-refuse-stunned";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-dwarf-refuse-cuffed";

        if (HasComp<WolfmedDownedComponent>(uid) || HasComp<KnockedDownComponent>(uid) || _standing.IsDown(uid))
            return "wg-dwarf-refuse-down";

        return null;
    }
}

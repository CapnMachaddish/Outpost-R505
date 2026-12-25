using Content.Server._WG.Wolfmed.Life;
using Content.Shared._Goobstation.ChronoLegionnaire.Components;
using Content.Shared._Starlight.Actions.Stasis;
using Content.Shared._WG.HelmLink;
using Content.Shared._WG.Synthetics;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceSynth;

/// <summary>What keeps somebody from using the parts in their chest or the programs in their head, and says so.</summary>
public sealed partial class WGSynthReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WolfmedShutdownSystem _shutdown = default!;

    /// <summary>Whether the body can't act now, with a popup that says why.</summary>
    public bool Refuses(EntityUid uid)
    {
        if (Reason(uid) is not { } reason)
            return false;

        Tell(uid, reason);
        return true;
    }

    /// <summary>A refusal or a notice only the body's own player sees.</summary>
    public void Tell(EntityUid uid, LocId text, PopupType type = PopupType.Small)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid, type);
    }

    /// <summary>Whether the body is dead, shut down or asleep.</summary>
    public bool IsOut(EntityUid uid)
    {
        return _shutdown.IsShutDown(uid) || _mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid);
    }

    /// <summary>Why the body can't act now, or null when it can.</summary>
    public LocId? Reason(EntityUid uid)
    {
        if (HasComp<AdminFrozenComponent>(uid) || HasComp<StasisFrozenComponent>(uid) || HasComp<InsideStasisComponent>(uid))
            return "wg-synth-refuse-frozen";

        if (IsOut(uid))
            return "wg-synth-refuse-out";

        if (HasComp<StunnedComponent>(uid))
            return "wg-synth-refuse-stunned";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-synth-refuse-cuffed";

        if (HasComp<WolfmedDownedComponent>(uid))
            return "wg-synth-refuse-downed";

        if (HasComp<WGLowPowerComponent>(uid))
            return "wg-synth-refuse-low-power";

        if (HasComp<WGHelmLinkComponent>(uid))
            return "wg-synth-refuse-helm";

        if (HasComp<MechPilotComponent>(uid))
            return "wg-synth-refuse-mech";

        return null;
    }
}
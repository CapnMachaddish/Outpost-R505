using Content.Server._WG.RaceProtogen.Visor;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// What keeps a machine person from using what its body can do, and says so. Also gives the moods of an IPC's own screen a wheel for
/// as long as its body is flesh and has no live screen.
/// </summary>
public sealed partial class WGIpcReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGProtogenVisorSystem _visors = default!;

    private static readonly EntProtoId MoodAction = "WGActionVisorMood";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBiotypeSettledEvent>(OnBiotypeSettled);
    }

    /// <summary>Change Screen has the moods on its wheel. A body that lost that action has another for them, and only then.</summary>
    private void OnBiotypeSettled(ref WGBiotypeSettledEvent args)
    {
        if (TerminatingOrDeleted(args.Mob) || !TryComp<WGProtogenVisorComponent>(args.Mob, out var visor) || visor.Kind != WGVisorKind.Screen)
            return;

        EntProtoId? action = HasComp<WGLiveScreenComponent>(args.Mob) ? (EntProtoId?) null : MoodAction;
        if (visor.Action != action)
            _visors.SetAction((args.Mob, visor), action);
    }

    /// <summary>Whether the body can't act now, with a popup that says why.</summary>
    public bool Refuses(EntityUid uid)
    {
        if (Reason(uid) is not { } reason)
            return false;

        Tell(uid, reason);
        return true;
    }

    /// <summary>Whether the body can act now, without telling anyone.</summary>
    public bool IsReady(EntityUid uid)
    {
        return Reason(uid) == null;
    }

    /// <summary>A refusal or a notice only the body's owner sees.</summary>
    public void Tell(EntityUid uid, LocId text)
    {
        _popup.PopupEntity(Loc.GetString(text), uid, uid);
    }

    private LocId? Reason(EntityUid uid)
    {
        if (_mobState.IsIncapacitated(uid) || HasComp<SleepingComponent>(uid))
            return "wg-ipc-refuse-out";

        if (HasComp<StunnedComponent>(uid))
            return "wg-ipc-refuse-stunned";

        if (TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-ipc-refuse-cuffed";

        if (HasComp<WolfmedDownedComponent>(uid))
            return "wg-ipc-refuse-downed";

        return null;
    }
}

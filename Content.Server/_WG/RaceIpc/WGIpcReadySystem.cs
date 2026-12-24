using Content.Shared._WG.Biotype;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// What keeps an IPC from using what its chassis can do, and says so. Also takes all of it off a body whose biotype
/// makes it flesh.
/// </summary>
public sealed partial class WGIpcReadySystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBiotypeAppliedEvent>(OnBiotypeApplied);
    }

    private void OnBiotypeApplied(ref WGBiotypeAppliedEvent args)
    {
        if (args.Biotype != WGBiotype.Organic || TerminatingOrDeleted(args.Mob))
            return;

        RemComp<WGLiveScreenComponent>(args.Mob);
        RemComp<WGMachineReadingComponent>(args.Mob);
        RemComp<WGPatchThroughComponent>(args.Mob);
        RemComp<WGServiceRecordComponent>(args.Mob);
        RemComp<WGIpcHabitComponent>(args.Mob);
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

    /// <summary>A refusal or a notice only the IPC itself sees.</summary>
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

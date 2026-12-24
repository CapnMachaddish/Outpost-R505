using Content.Shared._Mono.FireControl;
using Content.Shared._WG.WindowAccess;
using Content.Shared.ActionBlocker;

namespace Content.Server._Mono.FireControl;

public sealed partial class FireControlSystem
{
    [Dependency] private ActionBlockerSystem _wgBlocker = default!;
    [Dependency] private WGWindowAccessSystem _wgAccess = default!;

    /// <summary>
    /// Whether an actor keeps the gunnery window that just opened: whoever could open it by using the console, which takes
    /// in people beside it, spectators and an AI whose ship and cameras cover it.
    /// </summary>
    private bool WGAdmit(EntityUid console, BoundUIOpenedEvent args)
    {
        return args.UiKey is not FireControlConsoleUiKey.Key ||
               _wgAccess.Admit(console, args.UiKey, args.Actor, _wgAccess.MayOpen(console, args.UiKey, args.Actor));
    }

    /// <summary>
    /// Whether an actor with the gunnery window open may work the guns: not while stunned, cuffed, dead or only watching.
    /// Asked for every shot and cursor move, as all of that can change with the window open.
    /// </summary>
    internal bool WGMayWork(EntityUid console, EntityUid actor)
    {
        return _wgBlocker.CanInteract(actor, console);
    }
}

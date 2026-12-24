using Content.Shared.Interaction;
using Content.Shared.Silicons.StationAi;
using Content.Shared.UserInterface;

namespace Content.Shared._WG.WindowAccess;

/// <summary>
/// Checks the actor of windows the engine doesn't check itself, because they set <c>requireInputValidation: false</c> or
/// belong to one body. Each window's own system decides who may use it.
/// </summary>
public sealed partial class WGWindowAccessSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    /// <summary>
    /// Called first when a window opens: closes it at once for an actor who may not use it. Returns whether it stays open.
    /// </summary>
    public bool Admit(EntityUid window, Enum key, EntityUid actor, bool may)
    {
        if (may)
            return true;

        _ui.CloseUi(window, key, actor);
        return false;
    }

    /// <summary>
    /// Whether the actor could open this window by clicking its entity: in reach, passed by the engine's input validation
    /// and by the entity's own <c>ActivatableUI</c> conditions. Raises several events, so ask once, on opening.
    /// </summary>
    public bool MayOpen(EntityUid window, Enum key, EntityUid actor)
    {
        // An AI ignores the range of windows it has open, but reaches a machine only through its cameras.
        var anyRange = HasComp<IgnoreUIRangeComponent>(actor) && !HasComp<StationAiHeldComponent>(actor);
        if (!anyRange && !_interaction.InRangeAndAccessible(actor, window, _ui.GetUiRange(window, key)))
            return false;

        var validation = new BoundUserInterfaceMessageAttempt(actor, window, key, new OpenBoundInterfaceMessage());
        RaiseLocalEvent(ref validation);
        if (!validation.Cancelled)
            RaiseLocalEvent(window, ref validation);
        if (validation.Cancelled)
            return false;

        var byUser = new UserOpenActivatableUIAttemptEvent(actor, window);
        var byWindow = new ActivatableUIOpenAttemptEvent(actor);
        RaiseLocalEvent(actor, byUser);
        RaiseLocalEvent(window, byWindow);
        return !byUser.Cancelled && !byWindow.Cancelled;
    }
}

using Content.Shared._WG.Modsuits.RadialSelector;
using Content.Shared.Actions;

namespace Content.Client.UserInterface.Systems.Actions;

public sealed partial class ActionUIController
{
    /// <summary>
    /// How the wheels that haven't opened yet were asked for, by the entity their action comes from: true for a click on the action
    /// bar or in the actions window, false for a hotkey. The server may take a while to open one.
    /// </summary>
    private readonly Dictionary<EntityUid, bool> _wgWheels = new();

    /// <summary>Remembers how an action was used, if it opens a wheel.</summary>
    public void WgNoteUse(BaseActionComponent action, bool clicked)
    {
        if (action is { BaseEvent: IWGWheelActionEvent, Container: { } source })
            _wgWheels[source] = clicked;
    }

    /// <summary>Whether the wheel that opens on an entity now was asked for with a click. Forgets it, as the next is asked for anew.</summary>
    public bool WgTakeClick(EntityUid source)
    {
        return _wgWheels.Remove(source, out var clicked) && clicked;
    }
}

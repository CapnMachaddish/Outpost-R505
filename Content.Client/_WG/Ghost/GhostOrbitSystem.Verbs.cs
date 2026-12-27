using Content.Client.ContextMenu.UI;
using Content.Client.Verbs.UI;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Client._WG.Ghost;

// An admin's right click on an entry: the menu it would have in the world. The server says what is in it.
public sealed partial class GhostOrbitSystem
{
    /// <summary>How long the server has to answer for a target this client doesn't know.</summary>
    private static readonly TimeSpan VerbsTimeout = TimeSpan.FromSeconds(3);

    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>The target whose menu says that it is being asked for, and until when.</summary>
    private NetEntity _verbsFor;
    private TimeSpan _verbsUntil;

    /// <summary>Handles a key on an entry: the right mouse button, for an active admin.</summary>
    public void OnEntryKey(NetEntity target, GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIRightClick && OpenVerbs(target))
            args.Handle();
    }

    /// <summary>Opens the context menu of a target for an active admin. False when it doesn't, as for everybody else.</summary>
    public bool OpenVerbs(NetEntity target)
    {
        if (!target.Valid || !_admin.IsActive())
            return false;

        var verbs = _ui.GetUIController<VerbMenuUIController>();
        verbs.OpenVerbMenu(target, true);
        _verbsFor = NetEntity.Invalid;

        // Out of view, there is nothing to show until the server answers, and it doesn't for something that is gone.
        if (verbs.OpenMenu is not { } menu || TryGetEntity(target, out _))
            return true;

        Say(menu, "wg-ghost-orbit-verbs-waiting");
        _verbsFor = target;
        _verbsUntil = _timing.RealTime + VerbsTimeout;
        return true;
    }

    private void UpdateVerbs()
    {
        if (!_verbsFor.Valid || _timing.RealTime < _verbsUntil)
            return;

        var verbs = _ui.GetUIController<VerbMenuUIController>();
        if (verbs.OpenMenu is { Visible: true } menu && verbs.CurrentTarget == _verbsFor && verbs.CurrentVerbs.Count == 0)
            Say(menu, "wg-ghost-orbit-verbs-gone");

        _verbsFor = NetEntity.Invalid;
    }

    /// <summary>Puts one line in place of a menu's contents.</summary>
    private void Say(ContextMenuPopup menu, string text)
    {
        menu.MenuBody.RemoveAllChildren();
        _ui.GetUIController<ContextMenuUIController>().AddElement(menu, new ContextMenuElement(Loc.GetString(text)));
    }
}

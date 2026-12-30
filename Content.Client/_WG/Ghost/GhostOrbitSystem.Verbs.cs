using Content.Client._WG.GhostHide;
using Content.Client.ContextMenu.UI;
using Content.Client.Verbs.UI;
using Content.Shared._WG.Ghost;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.Ghost;

// A right click on an entry. An admin gets the menu it would have in the world, which the server fills; everybody else a
// short one of their own on people.
public sealed partial class GhostOrbitSystem
{
    /// <summary>How long the server has to answer for a target this client doesn't know.</summary>
    private static readonly TimeSpan VerbsTimeout = TimeSpan.FromSeconds(3);

    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private WGGhostHideSystem _hides = default!;

    /// <summary>The target whose menu says that it is being asked for, and until when.</summary>
    private NetEntity _verbsFor;
    private TimeSpan _verbsUntil;

    /// <summary>Handles a key on an entry: the right mouse button.</summary>
    public void OnEntryKey(NetEntity target, GUIBoundKeyEventArgs args)
    {
        if (args.Function == EngineKeyFunctions.UIRightClick && (OpenVerbs(target) || OpenShortMenu(target)))
            args.Handle();
    }

    /// <summary>What a player without staff rights can do with a listed person or ghost. False for anything else.</summary>
    public bool OpenShortMenu(NetEntity target)
    {
        var verbs = ShortVerbs(target);
        if (verbs.Count == 0)
            return false;

        _verbsFor = NetEntity.Invalid;
        _ui.GetUIController<VerbMenuUIController>().WgOpenVerbs(target, verbs);
        return true;
    }

    /// <summary>The entries of <see cref="OpenShortMenu"/>.</summary>
    public List<Verb> ShortVerbs(NetEntity target)
    {
        var verbs = new List<Verb>();
        if (!Model.TryGet(target, out var known) || !GhostOrbitModel.IsPerson(known) && known.Category != GhostOrbitCategory.Ghost)
            return verbs;

        verbs.Add(new Verb
        {
            Text = Loc.GetString("verb-follow-text"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/open.svg.192dpi.png")),
            Priority = 10,
            ClientExclusive = true,
            Act = () => Orbit(target),
        });
        verbs.Add(new Verb
        {
            Text = Loc.GetString("wg-ghost-hide-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/eye-low-vision.svg.192dpi.png")),
            ClientExclusive = true,
            Act = () => _hides.Ask(target, known.Name),
        });
        return verbs;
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

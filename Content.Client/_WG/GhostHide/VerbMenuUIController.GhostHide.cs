using System.Numerics;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;

namespace Content.Client.Verbs.UI;

public sealed partial class VerbMenuUIController
{
    /// <summary>Opens a verb menu at the pointer with only the given verbs, and asks the server for no more.</summary>
    public void WgOpenVerbs(NetEntity target, IEnumerable<Verb> verbs)
    {
        Close();
        var menu = _context.RootMenu;
        menu.MenuBody.RemoveAllChildren();
        CurrentTarget = target;
        CurrentVerbs = new SortedSet<Verb>(verbs);
        ExtraCategories = new List<VerbCategory>();
        OpenMenu = menu;
        FillVerbPopup(menu);
        menu.SetPositionLast();
        menu.Open(UIBox2.FromDimensions(UIManager.MousePositionScaled.Position, new Vector2(1, 1)));
    }
}

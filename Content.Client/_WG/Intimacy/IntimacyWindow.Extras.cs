using System.Linq;
using Content.Shared._WG.Intimacy;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

// What goes on beside the main action: a tail, orders to a partner in a trance, and warnings about the partner's plans.
internal sealed partial class IntimacyWindow
{
    private readonly BoxContainer _sideRow = Row(8);
    private readonly BoxContainer _orderRow = Row(6);
    private readonly RichTextLabel _partnerPlans = new() { Name = "PartnerPlans", Modulate = Rose, Visible = false };
    private string _extrasKey = string.Empty;

    private void BuildExtras()
    {
        _scene.AddChild(_partnerPlans);
        _scene.AddChild(_sideRow);
        _scene.AddChild(_orderRow);
    }

    private void UpdateExtras(IntimacyView view)
    {
        var key = string.Join('|', new object?[] { view.Side, view.SideFromPartner, string.Join(',', view.SideChoices),
            string.Join(',', view.Orders), view.PartnerLays, view.Denied, view.PartnerDenied });
        if (key == _extrasKey)
            return;

        _extrasKey = key;
        var plans = view.Denied ? "wg-intimacy-order-denied" : view.PartnerLays ? "wg-intimacy-partner-lays" : null;
        _partnerPlans.Visible = plans != null;
        if (plans != null)
            _partnerPlans.SetMessage(Loc.GetString(plans));

        ShowSide(view);
        ShowOrders(view);
    }

    private void ShowSide(IntimacyView view)
    {
        _sideRow.RemoveAllChildren();
        _sideRow.Visible = view.Side != null || view.SideChoices.Length > 0;
        if (!_sideRow.Visible)
            return;

        var line = new Label
        {
            Text = view.Side is { } side
                ? Describe(view, $"wg-intimacy-describe-{side}", view.SideFromPartner)
                : Loc.GetString("wg-intimacy-side"),
            HorizontalExpand = true, ClipText = true, VerticalAlignment = VAlignment.Center, Modulate = Lilac,
        };
        line.ToolTip = line.Text;
        _sideRow.AddChild(line);
        if (view.SideChoices.Length > 0)
        {
            var picker = new OptionButton { Name = "SideAction", MinWidth = 200, ToolTip = Loc.GetString("wg-intimacy-side-hint") };
            picker.AddItem(Loc.GetString("wg-intimacy-side-pick"), 0);
            picker.SetItemDisabled(0, true);
            for (var i = 0; i < view.SideChoices.Length; i++)
                picker.AddItem(Loc.GetString(_proto.Index<IntimacyActionPrototype>(view.SideChoices[i]).Name), i + 1);
            var choices = view.SideChoices;
            picker.OnItemSelected += args => _send(new IntimacyRequest(Revision, IntimacyCommand.StartSide, choices[args.Id - 1]));
            _sideRow.AddChild(picker);
        }

        if (view.Side == null)
            return;

        var stop = new Button { Name = "StopSide", Text = Loc.GetString("wg-intimacy-side-stop"), Modulate = Rose };
        stop.OnPressed += _ => _send(new IntimacyRequest(Revision, IntimacyCommand.StopSide));
        _sideRow.AddChild(stop);
    }

    private void ShowOrders(IntimacyView view)
    {
        _orderRow.RemoveAllChildren();
        _orderRow.Visible = view.Orders.Length > 0;
        if (!_orderRow.Visible)
            return;

        _orderRow.AddChild(new Label { Text = Loc.GetString("wg-intimacy-orders"), Modulate = Lilac, VerticalAlignment = VAlignment.Center });
        foreach (var order in view.Orders)
        {
            var button = new Button
            {
                Name = $"Order{order}",
                Text = Loc.GetString($"wg-intimacy-orders-{order}"),
                ToolTip = Loc.GetString($"wg-intimacy-orders-{order}-hint"),
                HorizontalExpand = true,
            };
            button.OnPressed += _ => _send(new IntimacyRequest(Revision, IntimacyCommand.Order, order: order));
            _orderRow.AddChild(button);
        }
    }

    /// <summary>Shows a player with an ovipositor the ways to lay eggs even while none is possible, and why not.</summary>
    private void LockedEggs(IntimacyView view, string[] offered, string[] words)
    {
        if (view.LayProblem is not { } problem || offered.Length == 0 || _page == Page.Recent)
            return;

        var locked = _proto.EnumeratePrototypes<IntimacyActionPrototype>()
            .Where(a => a.Eggs && a.ID != view.Action && !offered.Contains(a.ID) && Matches(a, words)
                && (_page != Page.Favorites || _favorites.Contains(a.ID))
                && (_region.SelectedId == 0 || (int) TargetRegion(a) == _region.SelectedId)
                && (_group.SelectedId == 0 || (int) a.Group + 1 == _group.SelectedId))
            .OrderBy(a => a.ID).ToArray();
        if (locked.Length == 0)
            return;

        var grid = new GridContainer { Name = "LockedEggs", Columns = 2, HorizontalExpand = true };
        foreach (var action in locked)
        {
            var key = Key($"Locked{action.ID}", "lock", Loc.GetString(action.Name));
            key.Disabled = true;
            key.ToolTip = Loc.GetString(problem);
            key.MinHeight = 34;
            grid.AddChild(key);
        }

        _body.AddChild(grid);
        Note(problem);
    }
}

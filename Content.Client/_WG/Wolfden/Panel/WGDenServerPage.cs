using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>How busy the server is and what it holds back, events for everybody, and the hub's shops.</summary>
public sealed class WGDenServerPage : ScrollContainer
{
    private readonly WGDenPanelDesk _desk;
    private readonly WGPanelLines _load = WGDenPanelDesk.Lines();
    private readonly WGPanelLines _steps = WGDenPanelDesk.Lines();
    private readonly WGPanelLines _zones = WGDenPanelDesk.Lines();
    private readonly WGPanelLines _itself = WGDenPanelDesk.Lines();
    private readonly WGDenEventsPart _events;
    private readonly BoxContainer _keepers = WGPlayerPanelParts.Stack(6);
    private readonly WGPanelBlock _shops;
    private WGDenLoadRow _now = new(0, 0, 0, 0, null, 0);
    private WGDenServerDetail _server = new();

    /// <summary>How many shopkeepers are listed, for tests.</summary>
    public int Keepers => _server.Keepers.Count;

    public WGDenServerPage(WGDenPanelDesk desk)
    {
        _desk = desk;
        HScrollEnabled = false;
        VerticalExpand = true;
        HorizontalExpand = true;
        var load = WGDenPanelDesk.Block("wg-den-panel-load");
        load.AddChild(_load);
        var steps = WGDenPanelDesk.Block("wg-den-panel-steps");
        steps.AddChild(WGDenPanelDesk.Note("wg-den-panel-steps-help"));
        steps.AddChild(_steps);
        var zones = WGDenPanelDesk.Block("wg-den-panel-page-zones");
        zones.AddChild(_zones);
        var itself = WGDenPanelDesk.Block("wg-den-panel-by-itself");
        itself.AddChild(WGDenPanelDesk.Note("wg-den-panel-settings-help"));
        itself.AddChild(_itself);

        // Two columns, as none of these blocks is wide.
        var left = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        left.AddChild(load);
        left.AddChild(zones);
        var right = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        right.AddChild(steps);
        right.AddChild(itself);
        var top = new WGPanelGrid(24, 0) { Columns = 2 };
        top.AddChild(left);
        top.AddChild(right);

        _events = new WGDenEventsPart(desk, () => true);
        var everywhere = WGPlayerPanelParts.Stack(4);
        everywhere.AddChild(WGPlayerPanelParts.Divider(WGPanelStyle.EdgeSoft, true));
        everywhere.AddChild(WGDenPanelDesk.Note("wg-den-panel-everywhere"));
        _shops = WGDenPanelDesk.Block("wg-den-board-keepers");
        _shops.AddChild(WGDenPanelDesk.Note("wg-den-board-trade-help"));
        _shops.AddChild(_keepers);

        var body = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        body.Margin = new Thickness(WGPlayerPanelSizes.PagePadding, 8);
        body.AddChild(top);
        body.AddChild(everywhere);
        body.AddChild(_events);
        body.AddChild(WGPlayerPanelParts.Divider(WGPanelStyle.EdgeSoft, true));
        body.AddChild(_shops);
        AddChild(body);
    }

    private static string Step(int step) => Loc.GetString($"wg-den-panel-step-{step}");

    public void Take(WGDenLoadRow load)
    {
        _now = load;
        _desk.Fill(_load, new List<(string, string)>
        {
            (Loc.GetString("wg-den-panel-line-step"), Step(load.Step)),
            (Loc.GetString("wg-den-panel-line-own"), Step(load.Own)),
            (Loc.GetString("wg-den-panel-line-asked"), Step(load.Asked)),
            (Loc.GetString("wg-den-panel-line-tick"), load.Strain > 0
                ? Loc.GetString("wg-den-panel-ms-strain", ("ms", WGDenPanelText.Number(load.TickMs)), ("strain", WGDenPanelText.Number(load.Strain)))
                : Loc.GetString("wg-den-panel-ms", ("ms", WGDenPanelText.Number(load.TickMs)))),
            (Loc.GetString("wg-den-panel-line-memory"), load.FreeGb is { } free ? Loc.GetString("wg-den-panel-gb", ("gb", WGDenPanelText.Number(free))) : Loc.GetString("wg-den-panel-unknown-yet")),
        });
        ShowSteps();
    }

    public void Take(WGDenServerDetail server)
    {
        _server = server;
        ShowSteps();
        _desk.Fill(_zones, new List<(string, string)>
        {
            (Loc.GetString("wg-den-panel-line-ready"), Loc.GetString(server.Ready ? "wg-den-panel-ready" : "wg-den-panel-not-ready")),
            (Loc.GetString("wg-den-panel-state-awake"), server.Awake.ToString()),
            (Loc.GetString("wg-den-panel-state-asleep"), server.Asleep.ToString()),
            (Loc.GetString("wg-den-panel-line-busy"), server.Busy.ToString()),
            (Loc.GetString("wg-den-board-homes"), server.Homes.ToString()),
            (Loc.GetString("wg-den-board-here"), server.Online.ToString()),
        });
        _desk.Fill(_itself, new List<(string, string)>
        {
            (Loc.GetString("wg-den-panel-line-empty"), Loc.GetString("wg-den-panel-after-seconds", ("count", WGDenPanelText.Number(server.EmptySeconds)))),
            (Loc.GetString("wg-den-panel-line-save"), Every(server.SaveMinutes, "wg-den-panel-every-minutes")),
            (Loc.GetString("wg-den-panel-line-event"), Every(server.EventMinutes, "wg-den-panel-about-minutes")),
            (Loc.GetString("wg-den-panel-line-land"), Every(server.ResetHours, "wg-den-panel-after-hours")),
        });
        _events.Show(server.Planned);
        ShowKeepers();
    }

    private static string Every(float number, string text) => number <= 0 ? Loc.GetString("wg-den-panel-never") : Loc.GetString(text, ("count", WGDenPanelText.Number(number)));

    private void ShowSteps()
    {
        var lines = _server.Limits.Select((limit, at) =>
        {
            var says = limit switch
            {
                { TickMs: > 0, FreeGb: > 0 } => Loc.GetString("wg-den-panel-limit-both", ("ms", WGDenPanelText.Number(limit.TickMs)), ("gb", WGDenPanelText.Number(limit.FreeGb))),
                { TickMs: > 0 } => Loc.GetString("wg-den-panel-limit-ms", ("ms", WGDenPanelText.Number(limit.TickMs))),
                { FreeGb: > 0 } => Loc.GetString("wg-den-panel-limit-gb", ("gb", WGDenPanelText.Number(limit.FreeGb))),
                _ => Loc.GetString("wg-den-panel-limit-off"),
            };
            return (Step(at + 1), at < _now.Step ? Loc.GetString("wg-den-panel-limit-now", ("limit", says)) : says);
        }).ToList();
        _desk.Fill(_steps, lines);
    }

    private void ShowKeepers()
    {
        _shops.Count = _server.Keepers.Count.ToString();
        if (!_desk.IsNew(_keepers, _server.Keepers.Select(keeper => $"{keeper}").Concat(_server.Goods.Select(goods => $"{goods}")).Append($"{_server.Open}")))
            return;

        _keepers.RemoveAllChildren();
        if (_server.Keepers.Count == 0)
            _keepers.AddChild(WGDenPanelDesk.Note("wg-den-panel-no-keepers"));
        foreach (var keeper in _server.Keepers)
        {
            var open = keeper.Keeper == _server.Open;
            _keepers.AddChild(WGDenPanelDesk.Entry(Loc.GetString("wg-den-panel-keeper", ("name", keeper.Name), ("sorts", keeper.Sorts), ("goods", keeper.Goods)),
                WGDenPanelDesk.Plain(open ? "wg-den-panel-close-shelves" : "wg-den-panel-open-shelves", "store", () => _desk.Send(new WGDenPanelShelvesMessage(open ? null : keeper.Keeper))),
                _desk.Button("wg-den-board-fill", "box-open", WGDenPanelAction.FillShelves, () => new WGDenPanelWish(WGDenPanelAction.FillShelves) { Keeper = keeper.Keeper }, toolTip: "wg-den-board-fill-help"),
                _desk.Button("wg-den-board-hungry", "cart-shopping", WGDenPanelAction.BuyAgain, () => new WGDenPanelWish(WGDenPanelAction.BuyAgain) { Keeper = keeper.Keeper }, toolTip: "wg-den-board-hungry-help",
                    blocked: () => keeper.Buys ? null : Loc.GetString("wg-den-panel-buys-nothing"))));
            if (keeper.Wants.Length > 0)
                _keepers.AddChild(WGPlayerPanelParts.Rich(Loc.GetString("wg-den-panel-keeper-wants", ("wants", keeper.Wants)), WGPanelStyle.Small));
            if (!open)
                continue;

            var goods = WGDenPanelDesk.Lines(300);
            goods.Margin = new Thickness(12, 0, 0, 6);
            foreach (var one in _server.Goods)
            {
                goods.AddChild(WGPlayerPanelParts.Line(one.Name, Loc.GetString("wg-den-panel-goods", ("left", one.Left), ("price", one.Price))));
            }

            _keepers.AddChild(goods);
        }
    }
}

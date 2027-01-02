using System.Linq;
using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>The stone in the middle of the hub: how it is, and why.</summary>
public sealed class WGDenStoneTab : WGDenZoneTab
{
    private readonly WGPanelLines _lines = WGDenPanelDesk.Lines();
    private readonly BoxContainer _causes = WGPlayerPanelParts.Stack(4);
    private readonly LineEdit _cause = WGDenPanelDesk.Field("wg-den-panel-cause-hint", 260, WGDenLimits.LongestText);
    private readonly LineEdit _strength = WGDenPanelDesk.Field("wg-den-board-strength", 90, 6, "1");
    private readonly LineEdit _minutes = WGDenPanelDesk.Field("wg-den-panel-stir-minutes-hint", 260, 6);

    public WGDenStoneTab(WGDenPanelDesk desk) : base(desk, "wg-den-board-mood")
    {
        var stone = WGDenPanelDesk.Block("wg-den-board-mood");
        stone.AddChild(_lines);
        var why = WGDenPanelDesk.Block("wg-den-board-causes");
        why.AddChild(_causes);
        foreach (var field in new[] { _cause, _strength, _minutes })
        {
            field.OnTextChanged += _ => Desk.Regate();
        }

        var stir = WGDenPanelDesk.Block("wg-den-board-stir", desk.Button("wg-den-board-stir", "bolt", WGDenPanelAction.Stir, () =>
        {
            var wish = Wish(WGDenPanelAction.Stir);
            wish.Text = _cause.Text;
            wish.Strength = WGDenPanelText.Typed(_strength.Text, 1) ?? 0;
            wish.Minutes = WGDenPanelText.Typed(_minutes.Text, 0) ?? 0;
            return wish;
        }, blocked: WhyNot));
        stir.AddChild(WGDenPanelDesk.Note("wg-den-board-stir-help"));
        stir.AddChild(WGDenPanelDesk.Row(_cause, _strength, _minutes));
        Body.AddChild(stone);
        Body.AddChild(why);
        Body.AddChild(stir);
    }

    private string? WhyNot()
    {
        if (_cause.Text.Trim().Length == 0)
            return Loc.GetString("wg-den-panel-type-cause");
        if (WGDenPanelText.Typed(_strength.Text, 1) is not { } strength || strength < WGDenLimits.LeastStir || strength > WGDenLimits.MostStir)
            return Loc.GetString("wg-den-panel-strength-help");

        return WGDenPanelText.Typed(_minutes.Text, 0) is >= 0 and <= WGDenLimits.LongestStir ? null : Loc.GetString("wg-den-panel-minutes-help");
    }

    public override bool Fits(WGDenZoneDetail zone) => zone.Hub != null;

    protected override void Show(WGDenZoneDetail zone)
    {
        if (zone.Hub is not { } hub)
            return;

        Desk.Fill(_lines, new List<(string, string)>
        {
            (Loc.GetString("wg-den-panel-line-mood"), Loc.GetString($"wg-den-board-mood-{hub.Mood.ToString().ToLowerInvariant()}")),
            (Loc.GetString("wg-den-panel-line-wear"), hub.Wear.ToString()),
        });
        if (!Desk.IsNew(_causes, hub.Causes.Select(cause => $"{cause}")))
            return;

        _causes.RemoveAllChildren();
        if (hub.Causes.Count == 0)
            _causes.AddChild(WGDenPanelDesk.Note("wg-den-panel-no-causes"));
        foreach (var cause in hub.Causes)
        {
            var left = cause.Minutes is { } minutes ? Loc.GetString("wg-den-board-minutes", ("minutes", minutes)) : Loc.GetString("wg-den-panel-until-calmed");
            _causes.AddChild(WGDenPanelDesk.Entry(Loc.GetString("wg-den-panel-cause-line", ("cause", cause.Name), ("strength", WGDenPanelText.Number(cause.Strength)), ("left", left)),
                Desk.Button("wg-den-board-calm", "check", WGDenPanelAction.Calm, () =>
                {
                    var wish = Wish(WGDenPanelAction.Calm);
                    wish.Text = cause.Name;
                    return wish;
                }, toolTip: "wg-den-board-calm-help")));
        }
    }
}

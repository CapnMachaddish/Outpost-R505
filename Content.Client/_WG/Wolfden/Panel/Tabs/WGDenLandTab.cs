using Content.Client._WG.PlayerPanel;
using Content.Shared._WG.Wolfden.Panel;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Wolfden.Panel.Tabs;

/// <summary>What the land is made of: new land for a home, and another hub for the hub, with a look at it first.</summary>
public sealed class WGDenLandTab : WGDenZoneTab
{
    private readonly WGPanelLines _lines = WGDenPanelDesk.Lines();
    private readonly Control _home;
    private readonly Control _hub;
    private readonly WGDenPicker _form = WGDenPanelDesk.Picker(200);
    private readonly WGDenPicker _folk = WGDenPanelDesk.Picker(200);
    private readonly LineEdit _number = WGDenPanelDesk.Field("wg-den-panel-number-hint", 160, 10);
    private readonly WGDenPlanView _plan = new();

    /// <summary>The plan that was asked for, for tests.</summary>
    public WGDenPlanView Plan => _plan;

    public WGDenLandTab(WGDenPanelDesk desk) : base(desk, "wg-den-board-land")
    {
        var land = WGDenPanelDesk.Block("wg-den-board-land");
        land.AddChild(_lines);
        Body.AddChild(land);

        var anew = WGDenPanelDesk.Block("wg-den-board-anew", desk.Button("wg-den-board-anew", "seedling", WGDenPanelAction.NewLand, () => Wish(WGDenPanelAction.NewLand), "wg-den-board-anew-warning",
            blocked: () => Zone.Home is { CanRenew: false } ? Loc.GetString("wg-den-panel-new-land-refused") : null));
        anew.AddChild(WGDenPanelDesk.Note("wg-den-panel-anew-help"));
        Body.AddChild(_home = anew);

        _number.OnTextChanged += _ => Desk.Regate();
        string? WhyNot() => Number == null ? Loc.GetString("wg-den-panel-number-help") : null;
        var another = WGDenPanelDesk.Block("wg-den-board-renew",
            desk.Button("wg-den-board-preview", "eye", WGDenPanelAction.PreviewHub, () => Hub(WGDenPanelAction.PreviewHub), toolTip: "wg-den-board-preview-help", blocked: WhyNot),
            desk.Button("wg-den-board-renew", "hammer", WGDenPanelAction.BuildHub, () => Hub(WGDenPanelAction.BuildHub), "wg-den-board-renew-warning",
                blocked: () => Zone.Hub is { Next.Length: > 0 } ? Loc.GetString("wg-den-panel-building-already") : WhyNot()));
        another.AddChild(WGDenPanelDesk.Note("wg-den-board-renew-help"));
        another.AddChild(WGDenPanelDesk.Row(_form, _folk, _number));
        another.AddChild(_plan);
        Body.AddChild(_hub = another);
    }

    /// <summary>The number that was typed, 0 for none, or null if it isn't one.</summary>
    private int? Number => _number.Text.Trim().Length == 0 ? 0 : int.TryParse(_number.Text.Trim(), out var number) && number > 0 ? number : null;

    public override bool Fits(WGDenZoneDetail zone) => zone.Home != null || zone.Hub != null;

    private WGDenPanelWish Hub(WGDenPanelAction action)
    {
        var wish = Wish(action);
        wish.Choice = _form.Picked;
        wish.Folk = _folk.Picked;
        wish.Number = Number ?? 0;
        return wish;
    }

    /// <summary>Shows a plan, and takes over what it came from, so that the next press builds just that one.</summary>
    public void ShowPlan(WGDenPanelPlanMessage plan)
    {
        _plan.Show(plan);
        _form.Pick(plan.Form);
        _folk.Pick(plan.Folk);
        _number.Text = plan.Number.ToString();
        Desk.Regate();
    }

    protected override void Cleared() => _plan.Show(null);

    protected override void Show(WGDenZoneDetail zone)
    {
        _home.Visible = zone.Home != null;
        _hub.Visible = zone.Hub != null;
        _form.Fill(Desk.Setup.Forms, "wg-den-panel-any-form");
        _folk.Fill(Desk.Setup.Folks, "wg-den-panel-any-folk");
        var lines = new List<(string, string)>();
        if (zone.Home is { } home)
        {
            lines.Add((Loc.GetString("wg-den-panel-line-shape"), home.Shape));
            lines.Add((Loc.GetString("wg-den-panel-line-resets"), home.Resets.ToString()));
            lines.Add((Loc.GetString("wg-den-board-due"), home.Due is { } due ? WGDenPanelText.Due(due) : Loc.GetString("wg-den-panel-never")));
        }
        else if (zone.Hub is { } hub)
        {
            lines.Add((Loc.GetString("wg-den-board-form"), hub.Form));
            lines.Add((Loc.GetString("wg-den-board-folk"), hub.Folk));
            lines.Add((Loc.GetString("wg-den-board-number"), hub.Number.ToString()));
            lines.Add((Loc.GetString("wg-den-panel-line-season"), hub.Season.ToString()));
            if (hub.Next.Length > 0)
                lines.Add((Loc.GetString("wg-den-board-hub-next"), hub.Next));
        }

        Desk.Fill(_lines, lines);
    }
}

using System.Numerics;
using Content.Client.Eui;
using Content.Shared._WG.RaceSkrell.Depth;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._WG.RaceSkrell.Depth;

/// <summary>A Skrell's insights this round, and the powers it can deepen.</summary>
[UsedImplicitly]
public sealed class WGSkrellDepthEui : BaseEui
{
    private readonly WGSkrellDepthWindow _window = new();
    private bool _closed;

    public WGSkrellDepthEui()
    {
        _window.OnDeepen += id => SendMessage(new WGSkrellDeepenMessage(id));
        _window.OnClose += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened()
    {
        base.Opened();
        _window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGSkrellDepthEuiState depth)
            _window.Show(depth);
    }

    public override void Closed()
    {
        base.Closed();
        _closed = true;
        _window.Close();
    }
}

/// <summary>Two lists: what the Skrell has seen, and a button for each way to deepen a power.</summary>
public sealed class WGSkrellDepthWindow : DefaultWindow
{
    public event Action<string>? OnDeepen;

    private readonly Label _status = new();
    private readonly BoxContainer _offers = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
    private readonly BoxContainer _insights = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };

    public WGSkrellDepthWindow()
    {
        Title = Loc.GetString("wg-centuries-window-title");
        MinSize = new Vector2(460, 420);

        var rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6, Margin = new Thickness(6), HorizontalExpand = true };
        rows.AddChild(_status);
        rows.AddChild(_offers);
        rows.AddChild(new Label { Text = Loc.GetString("wg-centuries-window-insights"), StyleClasses = { "LabelHeading" } });
        rows.AddChild(_insights);

        var scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(rows);
        Contents.AddChild(scroll);
    }

    public void Show(WGSkrellDepthEuiState state)
    {
        _status.Text = state.Open > 0
            ? Loc.GetString("wg-centuries-window-open", ("count", state.Open))
            : Loc.GetString("wg-centuries-window-next", ("count", state.UntilNext));

        _offers.RemoveAllChildren();
        foreach (var offer in state.Offers)
        {
            var button = new Button { Text = offer.Text, Disabled = state.Open <= 0 };
            button.OnPressed += _ => OnDeepen?.Invoke(offer.Id);
            _offers.AddChild(button);
        }

        _insights.RemoveAllChildren();
        foreach (var insight in state.Insights)
        {
            _insights.AddChild(new Label { Text = insight });
        }

        if (state.Insights.Count == 0)
            _insights.AddChild(new Label { Text = Loc.GetString("wg-centuries-window-none") });
    }
}

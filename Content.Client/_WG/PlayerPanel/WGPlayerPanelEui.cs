using Content.Client.Eui;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Eui;

namespace Content.Client._WG.PlayerPanel;

/// <summary>Client half of the Player Panel.</summary>
public sealed class WGPlayerPanelEui : BaseEui
{
    private readonly WGPlayerPanelWindow _window;

    public WGPlayerPanelEui()
    {
        _window = new WGPlayerPanelWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnMessage += SendMessage;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        switch (msg)
        {
            case WGPlayerPanelRosterMessage roster:
                _window.Players.Update(roster);
                break;
            case WGPlayerPanelViewMessage view:
                _window.SetView(view.View);
                break;
            case WGPlayerPanelSectionMessage section:
                _window.SetSection(section);
                break;
            case WGPlayerPanelResultMessage result:
                _window.SetResult(result.Done, result.Text);
                break;
            case WGPlayerPanelShowTabMessage tab:
                _window.BringTab(tab.Tab);
                if (tab.Search)
                    _window.Players.FocusSearch();

                break;
        }
    }

    public override void Opened()
    {
        base.Opened();
        _window.OpenCentered();
    }

    public override void Closed()
    {
        base.Closed();
        _window.Close();
    }
}

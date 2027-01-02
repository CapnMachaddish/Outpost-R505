using Content.Client.Eui;
using Content.Shared.Eui;

namespace Content.Client._WG.Wolfden.Panel;

/// <summary>The client's half of the Wolfden panel. The window takes everything the server sends.</summary>
public sealed class WGDenPanelEui : BaseEui
{
    private readonly WGDenPanelWindow _window = new();

    public WGDenPanelEui()
    {
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnMessage += SendMessage;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        _window.Take(msg);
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

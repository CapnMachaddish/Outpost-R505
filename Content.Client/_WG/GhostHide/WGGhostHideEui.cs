using Content.Client.Eui;
using Content.Shared._WG.GhostHide;
using Content.Shared.Eui;

namespace Content.Client._WG.GhostHide;

/// <summary>Client half of the Hidden Players panel.</summary>
public sealed class WGGhostHideEui : BaseEui
{
    private readonly WGGhostHidePanel _panel = new();
    private bool _closed;

    public WGGhostHideEui()
    {
        _panel.OnClose += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
        _panel.Refresh += () => SendMessage(new WGGhostHideRefreshMessage());
        _panel.Undo += ids => SendMessage(new WGGhostHideUndoMessage(ids));
    }

    public override void Opened()
    {
        _panel.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGGhostHideEuiState hides)
            _panel.SetState(hides);
    }

    public override void Closed()
    {
        _closed = true;
        _panel.Close();
    }
}

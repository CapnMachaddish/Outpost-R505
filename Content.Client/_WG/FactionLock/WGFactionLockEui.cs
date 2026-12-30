using Content.Client.Eui;
using Content.Shared._WG.FactionLock;
using Content.Shared.Eui;

namespace Content.Client._WG.FactionLock;

/// <summary>Client half of the staff panel for faction locks.</summary>
public sealed class WGFactionLockEui : BaseEui
{
    private readonly WGFactionLockWindow _window;

    public WGFactionLockEui()
    {
        _window = new WGFactionLockWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnMessage += SendMessage;
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGFactionLockEuiState locks)
            _window.UpdateState(locks);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        switch (msg)
        {
            case WGFactionLockFoundMessage found:
                _window.ShowFound(found);
                break;
            case WGFactionLockFrontMessage:
                _window.MoveToFront();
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

using Content.Client.Eui;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._WG.Wolfden.Homes;

/// <summary>The client half of the window in which somebody sees to their homes.</summary>
[UsedImplicitly]
public sealed class WGDenHomesEui : BaseEui
{
    private readonly WGDenHomesWindow _window = new();
    private bool _closed;

    public WGDenHomesEui()
    {
        _window.OnWish += SendMessage;
        _window.OnClose += () =>
        {
            if (!_closed)
                SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened() => _window.OpenCentered();

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGDenHomesEuiState homes)
            _window.Show(homes);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is WGDenHomesAnswer answer)
            _window.Answer(answer.Done);
    }

    public override void Closed()
    {
        base.Closed();
        _closed = true;
        _window.Close();
    }
}

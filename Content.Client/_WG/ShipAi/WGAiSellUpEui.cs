using Content.Client.Eui;
using Content.Shared._WG.ShipAi;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._WG.ShipAi;

/// <summary>Client half of the window in which an AI sells its ship.</summary>
[UsedImplicitly]
public sealed class WGAiSellUpEui : BaseEui
{
    private readonly WGAiSellUpWindow _window = new();

    public WGAiSellUpEui()
    {
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSell += () => SendMessage(new WGAiSellUpMessage());
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGAiSellUpEuiState offer)
            _window.UpdateState(offer);
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }
}

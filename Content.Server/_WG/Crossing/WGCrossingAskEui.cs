using Content.Server.EUI;
using Content.Shared._WG.Crossing;
using Content.Shared.Eui;

namespace Content.Server._WG.Crossing;

/// <summary>Asks somebody in an arch whether they want to go to the other server, as their game restarts for it. To close the window is a no.</summary>
public sealed class WGCrossingAskEui(string title, string text, string leave, Action<bool> answer) : BaseEui
{
    private bool _answered;

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => new WGCrossingAskEuiState(title, text, leave);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (msg is WGCrossingAskMessage said)
            Answer(said.Leave);
        if (!IsShutDown)
            Close();
    }

    public override void Closed()
    {
        base.Closed();
        Answer(false);
    }

    private void Answer(bool leave)
    {
        if (_answered)
            return;

        _answered = true;
        answer(leave);
    }
}

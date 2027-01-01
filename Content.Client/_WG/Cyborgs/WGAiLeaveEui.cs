using Content.Client.Eui;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._WG.Cyborgs;

/// <summary>Client half of the question whether an AI's player means to leave the core.</summary>
[UsedImplicitly]
public sealed class WGAiLeaveEui : BaseEui
{
    private readonly WGAiLeaveWindow _window = new();
    private int _revision;

    public WGAiLeaveEui()
    {
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnLeave += () => SendMessage(new WGAiLeaveMessage(_revision));
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not WGAiLeaveEuiState leave)
            return;

        _revision = leave.Revision;
        // Opened with its text in, or it would be centred on an empty window.
        _window.SetText(leave.Text);
        if (!_window.IsOpen)
            _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }
}

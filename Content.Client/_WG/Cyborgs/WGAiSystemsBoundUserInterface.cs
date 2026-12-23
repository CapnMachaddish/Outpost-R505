using Content.Shared._WG.Cyborgs;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Cyborgs;

/// <summary>An AI's menu of its ship's consoles and alarms.</summary>
public sealed class WGAiSystemsBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGAiSystemsWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGAiSystemsWindow>();
        _window.OnSend += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGAiSystemsState systems)
            _window?.UpdateState(systems);
    }
}

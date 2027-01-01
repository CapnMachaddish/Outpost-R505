using Content.Shared._WG.AiCockpit;
using Robust.Client.UserInterface;

namespace Content.Client._WG.AiCockpit;

/// <summary>An AI's search of its ship.</summary>
public sealed class WGAiFindBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGAiFindWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGAiFindWindow>();
        _window.OnSend += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGAiFindState found)
            _window?.UpdateState(found);
    }
}

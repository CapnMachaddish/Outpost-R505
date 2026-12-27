using Content.Shared._WG.RaceSynth.Software;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._WG.RaceSynth;

/// <summary>Client end of the program window; the server registers it by this class name.</summary>
[UsedImplicitly]
public sealed class WGProgramsBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGProgramsWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGProgramsWindow>();
        _window.Section.OnMessage += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGProgramsState programs)
            _window?.Update(programs);
    }
}

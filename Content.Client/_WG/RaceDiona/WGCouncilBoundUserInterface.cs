using Content.Shared._WG.RaceDiona;
using Robust.Client.UserInterface;

namespace Content.Client._WG.RaceDiona;

/// <summary>The window in which a Diona runs its council and hands its body over.</summary>
public sealed class WGCouncilBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private WGCouncilWindow? _window;

    public WGCouncilBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGCouncilWindow>();
        _window.OnSend += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGCouncilState council)
            _window?.UpdateState(council);
    }
}

/// <summary>The window in which a mind in a seat answers an offer.</summary>
public sealed class WGCouncilSeatBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private WGCouncilSeatWindow? _window;

    public WGCouncilSeatBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGCouncilSeatWindow>();
        _window.OnSend += SendMessage;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGCouncilSeatState seat)
            _window?.UpdateState(seat);
    }
}

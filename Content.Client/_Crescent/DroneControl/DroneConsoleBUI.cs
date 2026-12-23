using Content.Shared._Crescent.DroneControl;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Map;

namespace Content.Client._Crescent.DroneControl;

[UsedImplicitly]
public sealed partial class DroneConsoleBoundUserInterface : BoundUserInterface
{
    [Dependency] private IEntityManager _entMan = default!;

    private DroneConsoleWindow? _window;

    public DroneConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DroneConsoleWindow>();

        _window.OnMoveOrder += OnMoveOrder;
        _window.OnAttackOrder += OnAttackOrder;
        _window.OnParkOrder += OnParkOrder; // WOLFGATE(Drones): the Park key
        _window.SetConsole(Owner);
    }

    private void OnMoveOrder(EntityCoordinates coord)
    {
        if (_window == null)
            return;

        var selected = _window.SelectedDrones;
        if (selected.Count == 0)
            return;

        SendMessage(new DroneConsoleMoveMessage(selected, _entMan.GetNetCoordinates(coord)));
    }

    private void OnAttackOrder(EntityCoordinates coord)
    {
        if (_window == null)
            return;

        var selected = _window.SelectedDrones;
        if (selected.Count == 0)
            return;

        SendMessage(new DroneConsoleTargetMessage(selected, _entMan.GetNetCoordinates(coord)));
    }

    // WOLFGATE(Drones) START: the Park key
    private void OnParkOrder()
    {
        if (_window is { SelectedDrones.Count: > 0 })
            SendMessage(new Content.Shared._WG.Drones.WGDroneParkMessage(_window.SelectedDrones));
    }
    // WOLFGATE END

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is DroneConsoleBoundUserInterfaceState cast)
        {
            _window?.UpdateState(cast);
        }
    }
}

using Content.Client.Eui;
using Content.Shared._WG.ShiftEnd;
using Content.Shared.Eui;

namespace Content.Client._WG.ShiftEnd;

/// <summary>Client half of the shift-end panel.</summary>
public sealed class WGShiftEndEui : BaseEui
{
    private readonly WGShiftEndWindow _window;

    public WGShiftEndEui()
    {
        _window = new WGShiftEndWindow();
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.OnSellShip += () => SendMessage(new WGShiftEndSellShipMessage());
        _window.OnSellVehicle += vehicle => SendMessage(new WGShiftEndSellVehicleMessage(vehicle));
        _window.OnDeposit += () => SendMessage(new WGShiftEndDepositMessage());
        _window.OnWithdraw += amount => SendMessage(new WGShiftEndWithdrawMessage(amount));
        _window.OnSavings += (amount, toSavings) => SendMessage(new WGShiftEndSavingsMessage(amount, toSavings));
        _window.OnTickets += () => SendMessage(new WGShiftEndCashTicketsMessage());
        _window.OnContracts += () => SendMessage(new WGShiftEndCollectContractsMessage());
        _window.OnStoreBox += () => SendMessage(new WGShiftEndBoxDepositMessage());
        _window.OnBuyBox += box => SendMessage(new WGShiftEndBoxPurchaseMessage(box));
        _window.OnTakeBox += box => SendMessage(new WGShiftEndBoxWithdrawMessage(box));
        _window.OnReclaimBox += box => SendMessage(new WGShiftEndBoxReclaimMessage(box));
        _window.OnCryo += () => SendMessage(new WGShiftEndCryoMessage());
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is WGShiftEndEuiState shiftEnd)
            _window.UpdateState(shiftEnd);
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

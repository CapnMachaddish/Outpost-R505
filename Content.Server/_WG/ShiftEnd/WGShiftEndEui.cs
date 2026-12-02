using Content.Server.EUI;
using Content.Shared._WG.ShiftEnd;
using Content.Shared.Eui;

namespace Content.Server._WG.ShiftEnd;

/// <summary>Server half of one player's shift-end panel: sends their state and runs their buttons.</summary>
public sealed class WGShiftEndEui(WGShiftEndSystem system) : BaseEui
{
    public override void Closed()
    {
        base.Closed();
        system.Closed(this);
    }

    public override EuiStateBase GetNewState()
    {
        return system.BuildState(Player);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        switch (msg)
        {
            case WGShiftEndSellShipMessage:
                system.SellShip(Player);
                break;
            case WGShiftEndSellVehicleMessage vehicle:
                system.SellVehicle(Player, vehicle.Vehicle);
                break;
            case WGShiftEndWithdrawMessage withdraw:
                system.Withdraw(Player, withdraw.Amount);
                break;
            case WGShiftEndDepositMessage:
                system.Deposit(Player);
                break;
            case WGShiftEndSavingsMessage savings:
                system.MoveSavings(Player, savings.Amount, savings.ToSavings);
                break;
            case WGShiftEndCashTicketsMessage:
                system.CashTickets(Player);
                break;
            case WGShiftEndCollectContractsMessage:
                system.CollectContracts(Player);
                break;
            case WGShiftEndBoxPurchaseMessage purchase:
                system.BuyBox(Player, purchase.Box);
                break;
            case WGShiftEndBoxDepositMessage:
                system.StoreBox(Player);
                break;
            case WGShiftEndBoxWithdrawMessage withdrawBox:
                system.TakeBox(Player, withdrawBox.Box);
                break;
            case WGShiftEndBoxReclaimMessage reclaim:
                system.ReclaimBox(Player, reclaim.Box);
                break;
            case WGShiftEndCryoMessage:
                system.Cryo(Player);
                return;
        }

        if (!IsShutDown)
            StateDirty();
    }
}

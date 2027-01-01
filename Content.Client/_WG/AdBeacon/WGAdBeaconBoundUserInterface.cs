using Content.Shared._Mono.Economy.Components;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Containers.ItemSlots;
using Robust.Client.UserInterface;

namespace Content.Client._WG.AdBeacon;

/// <summary>Opens the ad beacon's window and sends its changes.</summary>
public sealed class WGAdBeaconBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGAdBeaconWindow? _window;

    protected override void Open()
    {
        base.Open();

        var cash = EntMan.System<WGAdBeaconCashSystem>();
        _window = this.CreateWindow<WGAdBeaconWindow>();
        _window.GetCash = () => cash.GetCash(Owner);
        _window.OnSave += settings => SendMessage(new WGAdBeaconSaveMessage(settings));
        _window.OnSwitch += enabled => SendMessage(new WGAdBeaconSwitchMessage(enabled));
        _window.OnWithdraw += Withdraw;
    }

    private void Withdraw()
    {
        if (EntMan.TryGetComponent<CreditReceiverComponent>(Owner, out var receiver))
            SendMessage(new ItemSlotButtonPressedEvent(receiver.CashSlotName, tryInsert: false));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is WGAdBeaconState beacon)
            _window?.UpdateState(beacon);
    }
}

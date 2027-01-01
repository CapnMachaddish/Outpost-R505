using Content.Shared._WG.ShipCommand;

namespace Content.Client.VendingMachines;

public sealed partial class VendingMachineBoundUserInterface
{
    /// <summary>Asks the server what the viewer pays at this machine; the answer refills the menu.</summary>
    private void WgRequestTerms()
    {
        if (_menu != null)
            SendMessage(new WGVendorTermsRequestMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is not WGVendorTermsMessage terms || _menu == null)
            return;

        _menu.WgTerms = terms;
        _menu.Populate(_cachedInventory, _mod, _balance, _cashSlotBalance, _requiresCash);
    }
}

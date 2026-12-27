using Content.Server._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// The player's bank ledger on the Player Panel's Record tab. Only a button: the ledger's window asks the server
/// itself, which checks the flag and logs the view.
/// </summary>
public sealed class WGBankLedgerSection : WGPlayerPanelSection
{
    public override string Id => "BankLedger";
    public override string Tab => WGPlayerPanelIds.Record;
    public override LocId Name => "wg-bank-ledger-section";
    public override string Icon => "coins";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 920;
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

    public override WGPlayerPanelData? GetData(WGPlayerPanelRequest request, object? loaded)
    {
        return null;
    }
}

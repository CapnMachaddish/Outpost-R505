using Content.Server._WG.BankLedger;

namespace Content.Server._NF.Shipyard.Systems;

public sealed partial class ShipyardSystem
{
    /// <summary>Labels ship purchases and sales in the bank ledger (#1347).</summary>
    [Dependency] private WGBankLedgerSystem _wgLedger = default!;
}

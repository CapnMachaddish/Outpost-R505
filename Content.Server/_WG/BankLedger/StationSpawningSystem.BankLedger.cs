using Content.Server._WG.BankLedger;

namespace Content.Server.Station.Systems;

public sealed partial class StationSpawningSystem
{
    /// <summary>Labels the loadout charge at spawn in the bank ledger (#1347).</summary>
    [Dependency] private WGBankLedgerSystem _wgLedger = default!;
}

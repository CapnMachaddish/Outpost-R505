using Content.Server._WG.BankLedger;
using Content.Shared._WG.BankLedger;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    [Dependency] private WGBankLedgerSystem _wgLedger = default!;

    /// <summary>Records a change to the bank account of the character in a player's slot in its ledger (#1347).</summary>
    private void WgLedger(Guid user, int slot, long amount, long balanceAfter, (WGBankLedgerKind Kind, string Note)? label = null)
    {
        _wgLedger.Record(user, slot, amount, balanceAfter, label);
    }

    /// <summary>The ledger label open when an offline change starts, before its database save.</summary>
    private (WGBankLedgerKind Kind, string Note)? WgLedgerLabel()
    {
        return _wgLedger.CurrentReason();
    }
}

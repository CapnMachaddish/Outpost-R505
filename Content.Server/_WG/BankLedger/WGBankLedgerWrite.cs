using Content.Shared._WG.BankLedger;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// A bank ledger row waiting to be written, for the character in a player's slot. <see cref="Retried"/> marks one whose
/// batch failed before.
/// </summary>
public readonly record struct WGBankLedgerWrite(Guid UserId, int Slot, DateTime Time, WGBankLedgerKind Kind, long Amount,
    long BalanceAfter, string Note, bool Retried = false);

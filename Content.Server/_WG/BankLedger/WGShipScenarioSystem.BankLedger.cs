using Content.Server._WG.BankLedger;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Robust.Shared.Player;

namespace Content.Server._WG.RoundSetup;

public sealed partial class WGShipScenarioSystem
{
    /// <summary>Labels crew ship payments and refunds in the bank ledger (#1347).</summary>
    [Dependency] private WGBankLedgerSystem _bankLedger = default!;

    /// <summary>Pays a crew ship contribution back, as a crew payment for that ship in the bank ledger.</summary>
    private bool RefundDeposit(ICommonSession session, PlayerPreferences preferences, HumanoidCharacterProfile profile, PendingRefund refund)
    {
        using var reason = _bankLedger.Reason(WGBankLedgerKind.CrewPayment, refund.Vessel);
        return _bank.TryBankDeposit(session, preferences, profile, refund.Amount, out _);
    }
}

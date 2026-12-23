using System.Linq;
using Content.Server._WG.Drydock;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Contracts;
using Content.Shared.Database;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>
/// Repairs in place of cash: for a while after a ship combat contract pays out, each of its crew may hand their share
/// back for repair credit worth a fifth more, good only for one ship at the drydock.
/// </summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGDrydockSystem _drydock = default!;

    /// <summary>
    /// Thalers of repairs for each thaler handed back. Kept close to 1: a repair is capped at half the ship's price, so a
    /// ship stripped bare is rebuilt for less than its parts are worth, and a higher rate would make that pay sooner.
    /// </summary>
    public const float RepairRate = 1.2f;

    /// <summary>Shares smaller than this aren't offered as repairs.</summary>
    public const int MinRepairPay = 1000;

    public static readonly TimeSpan RepairWindow = TimeSpan.FromMinutes(20);

    private readonly Dictionary<WGContractHolder, List<RepairOffer>> _repairOffers = new();

    private sealed record RepairOffer(WGContract Contract, int Pay, TimeSpan Until);

    private static int RepairValue(int pay) => (int) MathF.Round(pay * RepairRate);

    /// <summary>Offers a crew member of a finished ship combat contract repairs for the share they were just paid.</summary>
    internal void OfferRepairs(WGContract contract, WGContractHolder member, int pay)
    {
        if (pay < MinRepairPay || Objective(contract) is not (WGContractBounty or WGContractEscort or WGContractPicket))
            return;

        var offers = _repairOffers.GetOrNew(member);
        offers.RemoveAll(offer => _timing.CurTime >= offer.Until);
        offers.Add(new RepairOffer(contract, pay, _timing.CurTime + RepairWindow));
        Tell(member, Loc.GetString("wg-contract-repairs-offer", ("pay", pay), ("value", RepairValue(pay)),
            ("minutes", (int) RepairWindow.TotalMinutes)));
    }

    /// <summary>Hands a paid share back for repair credit. Returns why not, or null once it is done.</summary>
    public string? TryTakeRepairs(EntityUid mob, int id)
    {
        if (HolderOf(mob) is not { } holder)
            return Loc.GetString("wg-contract-locked-no-character");

        if (!_repairOffers.TryGetValue(holder, out var offers)
            || offers.Find(o => o.Contract.Id == id && _timing.CurTime < o.Until) is not { } offer)
            return Loc.GetString("wg-contract-repairs-gone");

        if (_drydock.RepairShip(mob) is not { } ship)
            return Loc.GetString("wg-contract-repairs-no-ship");

        using var ledgerReason = _bankLedger.Reason(WGBankLedgerKind.Contract, Title(offer.Contract));
        if (!_bank.TryBankWithdraw(mob, offer.Pay))
            return Loc.GetString("wg-contract-repairs-spent", ("pay", offer.Pay));

        offers.Remove(offer);
        var value = RepairValue(offer.Pay);
        _drydock.GiveCredit(mob, ship, value);
        Tell(holder, Loc.GetString("wg-contract-repairs-taken", ("pay", offer.Pay), ("value", value), ("ship", Name(ship))));
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(mob):player} gave back {offer.Pay} of pay for contract #{id} for {value} of repairs to {ToPrettyString(ship)}");
        _dirty = true;
        return null;
    }

    /// <summary>Marks the finished contracts a viewer may still take as repairs, adding those a crewmate held.</summary>
    private void ViewRepairs(WGContractBoardState state, WGContractHolder viewer)
    {
        if (!_repairOffers.TryGetValue(viewer, out var offers))
            return;

        foreach (var offer in offers.Where(o => _timing.CurTime < o.Until))
        {
            var view = state.History.Find(v => v.Id == offer.Contract.Id);
            if (view == null)
            {
                view = View(offer.Contract);
                view.Holder = ShownName(offer.Contract.Character);
                state.History.Insert(0, view);
            }

            view.RepairPay = offer.Pay;
            view.RepairValue = RepairValue(offer.Pay);
        }
    }
}

using Content.Shared._Mono.Traits.Physical;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>An Ironman can't draw on a bank account, so contract and bounty pay waits for them in cash at a contracts board.</summary>
public sealed partial class WGContractSystem
{
    private static readonly EntProtoId Cash = "SpaceCash";

    /// <summary>Whether a mob is paid in cash at a board rather than into the bank.</summary>
    private bool PaidInCash(EntityUid mob) => HasComp<IronmanComponent>(mob);

    /// <summary>Holds a bounty for an Ironman at the contracts boards. False for anyone else, who is paid by bank.</summary>
    public bool TryHoldCash(ICommonSession session, int amount)
    {
        if (amount <= 0 || session.AttachedEntity is not { } mob || !PaidInCash(mob) || HolderOf(mob) is not { } holder)
            return false;

        _owed[holder] = _owed.GetValueOrDefault(holder) + amount;
        Tell(holder, Loc.GetString("wg-contract-cash-held", ("pay", amount)));
        return true;
    }

    /// <summary>Hands an Ironman everything they are owed, in thalers.</summary>
    private void PayCash(WGContractHolder holder, EntityUid mob, int amount)
    {
        _owed.Remove(holder);
        GiveCredits(mob, Cash, amount);
        Tell(holder, Loc.GetString("wg-contract-owed-cash", ("pay", amount)));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} took {amount} owed contract and bounty pay in cash");
    }
}

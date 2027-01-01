using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared._WG.VgContracts;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.VgContracts;

/// <summary>A client or signer who moves to another server on the same database cancels the contract.</summary>
public sealed partial class WGVgContractSystem
{
    /// <summary>How often a debt or a refund of a player who moved is tried before their account is let go without it.</summary>
    private const int MoveTries = 3;

    /// <summary>Whether a player is the client or signer of a contract that isn't settled. A plain debt doesn't count.</summary>
    internal bool Binds(NetUserId user) => _contracts.Values.Any(c => Binds(c, user));

    private static bool Binds(WGVgContract contract, NetUserId user) => contract.Live && Party(contract, user)
        && (contract.Saving || contract.Status != WGVgContractStatus.Owed || contract.Reserved > 0);

    private static bool Party(WGVgContract contract, NetUserId user) => contract.Client.User == user || contract.Signer?.User == user;

    /// <summary>
    /// Cancels the contracts of a player who moved to another server. Confirmed work is paid, and by a client who moved
    /// also work that is only reported done. A signer who moved pays back the advance for the rest; the advance of a client
    /// who moved is the crew's, as when a client cancels. Payments take a moment, so this is asked again until <see cref="Binds(NetUserId)"/> is false.
    /// </summary>
    internal void CancelFor(NetUserId user)
    {
        // Their own reserves come free before they have to pay anything back.
        foreach (var contract in _contracts.Values.Where(c => Binds(c, user)).OrderBy(c => c.Client.User != user).ToList())
        {
            if (!contract.Saving)
                CancelMoved(contract, user);
        }
    }

    private void CancelMoved(WGVgContract contract, NetUserId user)
    {
        if (contract.Status == WGVgContractStatus.Open)
        {
            Close(contract, WGVgCloseReason.Withdrawn);
            PushAll();
            return;
        }

        // A client can't get out of paying for reported work by moving. They may never have agreed to it, so staff can see it.
        if (contract.Client.User == user && contract.Status is (WGVgContractStatus.Awaiting or WGVgContractStatus.Disputed))
        {
            _adminLog.Add(LogType.Action, LogImpact.High,
                $"Viper contract #{contract.Id}: client {contract.Client.Character} ({user}) moved to another server and is charged {contract.Rest} for work {contract.SignerName} ({contract.Signer?.User}) reported done, never confirmed by the client ({contract.Status})");
            contract.Status = WGVgContractStatus.Owed;
            contract.Due = contract.Rest;
            contract.DueSince = _timing.CurTime;
        }

        if (contract.Due > 0 && contract.MoveTries.Due < MoveTries)
        {
            contract.MoveTries.Due++;
            Disburse(contract, contract.Due, away: true);
            if (contract.Saving || contract.Due > 0 || !contract.Live)
                return;
        }

        if (contract.Status != WGVgContractStatus.Owed && contract.Signer is { } signer && signer.User == user && Unearned(contract) is > 0 and var refund)
        {
            if (contract.MoveTries.Refund < MoveTries)
            {
                contract.MoveTries.Refund++;
                BeginTransfer(contract, signer, new[] { contract.Client }, refund, 0, () =>
                {
                    contract.Paid -= refund;
                    _take -= refund;
                    FinishMove(contract, user);
                }, Loc.GetString("wg-vg-contracts-error-cannot-repay", ("amount", refund)), away: true);
                contract.Dropping = contract.Saving;
                return;
            }

            _adminLog.Add(LogType.Action, LogImpact.High, $"Viper contract #{contract.Id}: could not refund {refund} of a signer who moved to another server");
        }

        FinishMove(contract, user);
    }

    private void FinishMove(WGVgContract contract, NetUserId user)
    {
        foreach (var target in contract.Targets.Where(t => t.State is WGVgTargetState.Pending or WGVgTargetState.Review))
            target.State = WGVgTargetState.Gone;

        var client = contract.Client.User == user;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Viper contract #{contract.Id} cancelled with {contract.Due} due: its {(client ? "client" : "signer")} {user} moved to another server");
        // What could not be paid stays on the book as a debt, without the reserve that kept the account here.
        Hold(contract, 0);
        if (contract.Due > 0)
            contract.Status = WGVgContractStatus.Owed;
        else
            Close(contract, client ? WGVgCloseReason.Cancelled : WGVgCloseReason.Dropped);

        var note = Loc.GetString("wg-vg-contracts-notify-moved", ("id", contract.Id),
            ("name", client ? contract.Client.Character : contract.SignerName));
        Notify(contract.Client, note);
        NotifyVipers(contract, note);
        PushAll();
    }

    /// <summary>The part of the advance that is for work not confirmed as done.</summary>
    private static int Unearned(WGVgContract contract)
    {
        return contract.Targets.Count == 0
            ? contract.Before
            : contract.Targets.Select((t, i) => t.State == WGVgTargetState.Done ? 0 : WGVgContractRules.Share(contract.Before, i, contract.Targets.Count)).Sum();
    }

    /// <summary>Whether a payer has left, with a bound account that is stored. The payment itself then checks the balance.</summary>
    private bool StoredPayer(WGVgContract contract, WGContractHolder payer)
    {
        return !_prefs.TryGetCachedPreferences(payer.User, out _)
            && contract.Accounts.TryGetValue(payer, out var account) && account.Persistent;
    }
}

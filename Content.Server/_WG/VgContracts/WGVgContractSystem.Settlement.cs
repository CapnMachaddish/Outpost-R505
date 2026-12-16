using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._Mono.CCVar;
using Content.Shared.Preferences;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.ShiftEnd;
using Content.Shared._WG.VgContracts;
using Content.Shared.Database;
using Robust.Shared.Enums;

namespace Content.Server._WG.VgContracts;

/// <summary>Signing reserves, crew pay and expiry of private contracts.</summary>
public sealed partial class WGVgContractSystem
{
    [Dependency] private WGRoundSetupSystem _crews = default!;
    [Dependency] private WGShiftEndSystem _shift = default!;

    private static readonly TimeSpan OfferLifetime = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan WorkLifetime = TimeSpan.FromHours(4);

    private bool Eligible(WGContractHolder person) =>
        _players.TryGetSessionById(person.User, out var session) && session.Status == SessionStatus.InGame
        && _newbie.TryGetTagged(session, out var tagged) && !tagged;

    private static int SigningCost(WGVgContract contract, int price) =>
        contract.PayMode == WGVgPayMode.Secured ? price : WGVgContractRules.Before(price, contract.PayMode);

    /// <summary>A hold leaves the balance intact, including when a client disconnects or a round ends.</summary>
    private void Hold(WGVgContract contract, int amount)
    {
        if (contract.PayMode != WGVgPayMode.Secured || contract.Reserved == amount)
            return;

        _bank.ChangeViperHold(contract.Client.User, contract.Accounts[contract.Client].Slot, amount - contract.Reserved);
        contract.Reserved = amount;
    }

    private void ReleaseShare(WGVgContract contract, WGVgTarget target)
    {
        if (contract.Reserved > 0)
            Hold(contract, Math.Max(0, contract.Reserved - WGVgContractRules.Share(contract.Price, contract.Targets.IndexOf(target), contract.Targets.Count)));
    }

    /// <summary>Freeze crew membership when signing. A client or concealed target cannot share the proceeds.</summary>
    private List<WGContractHolder> Signers(WGVgContract contract, WGContractHolder signer)
    {
        var crew = new List<WGContractHolder> { signer };
        foreach (var (_, body) in _crews.CrewInRound(signer.User))
        {
            if (IsViper(body) && _holders.HolderOf(body) is { } member && !crew.Contains(member)
                && member != contract.Client && !Hidden(contract, member))
                crew.Add(member);
        }

        return crew;
    }

    /// <summary>Pay the frozen crew directly. The client's hold stays in place until the whole batch commits.</summary>
    private string? Disburse(WGVgContract contract, int amount, WGVgTarget? target = null)
    {
        var release = contract.PayMode == WGVgPayMode.Secured ? amount : 0;
        var error = Loc.GetString("wg-vg-contracts-error-cannot-pay", ("amount", amount));
        return BeginTransfer(contract, contract.Client, contract.Crew, amount, release,
            () => Settled(contract, amount, target), error);
    }

    /// <summary>A null error accepts a request. Only the completion callback can sign, drop or settle work.</summary>
    private string? BeginTransfer(WGVgContract contract, WGContractHolder payer, IReadOnlyList<WGContractHolder> recipients,
        int amount, int release, Action committed, string error)
    {
        if (contract.Saving)
            return NoContract;
        if (amount == 0)
        {
            committed();
            return null;
        }

        if (release > contract.Reserved || recipients.Count == 0 || !_cfg.GetCVar(MonoCVars.DepositEnabled)
            || !CanCover(payer, amount - release, contract) || !BindAccount(contract, payer))
            return error;

        var persistent = contract.Accounts[payer].Persistent;
        var batch = new List<WGVgPayment>();
        for (var i = -1; i < recipients.Count; i++)
        {
            var holder = i < 0 ? payer : recipients[i];
            var delta = i < 0 ? -amount : WGVgContractRules.Share(amount, i, recipients.Count);
            if (delta == 0)
                continue;
            if (batch.Any(p => p.User == holder.User) || !BindAccount(contract, holder))
                return error;

            var account = contract.Accounts[holder];
            if (account.Persistent != persistent || _bank.ViperPaymentPending(holder.User))
                return error;

            int? balance = null;
            if (_prefs.TryGetCachedPreferences(holder.User, out var prefs)
                && prefs.Characters.GetValueOrDefault(account.Slot) is HumanoidCharacterProfile profile)
            {
                balance = profile.BankBalance;
                var minimum = i < 0 ? _bank.ViperHold(holder.User, account.Slot) - release : 0;
                if ((long) profile.BankBalance + delta < minimum || (long) profile.BankBalance + delta > int.MaxValue)
                    return error;
            }
            else if (!persistent)
                return error;

            batch.Add(new WGVgPayment(holder.User, account.Slot, delta, balance));
        }

        contract.Saving = true;
        var task = _bank.PayVipers(batch.ToArray(), persistent);
        if (!task.IsCompletedSuccessfully)
        {
            _ = FinishTransfer(task, contract, committed, error);
            return null;
        }

        contract.Saving = false;
        if (!task.GetAwaiter().GetResult())
            return error;

        committed();
        return null;
    }

    private async Task FinishTransfer(Task<bool> task, WGVgContract contract, Action committed, string error)
    {
        var success = false;
        try
        {
            success = await task;
        }
        catch (Exception e)
        {
            Log.Error($"Viper payment #{contract.Id}: {e}");
        }

        contract.Saving = false;
        contract.Dropping = false;
        if (Get(contract.Id) != contract)
            return;

        if (success)
            committed();
        else
        {
            Notify(contract.Client, error);
            NotifyVipers(contract, error);
        }

        if (contract.Queued > 0)
        {
            var queued = contract.Queued;
            contract.Queued = 0;
            Disburse(contract, queued);
        }
        PushAll();
    }

    /// <summary>Settle confirmed debts during emergency shutdown and release unearned balances.</summary>
    internal void ExpireContracts(bool ending = false)
    {
        foreach (var contract in _contracts.Values.Where(c => c.Live).ToList())
        {
            if (contract.Saving)
                continue;

            if (ending && contract.Due > 0 && Body(contract.Client) is { } client)
                Pay(client, contract.Id);

            if (contract.Saving || !contract.Live || contract.Status == WGVgContractStatus.Owed
                || !ending && contract.Expires > _timing.CurTime)
                continue;

            if (ending && contract.Status is (WGVgContractStatus.Active or WGVgContractStatus.Disputed or WGVgContractStatus.Awaiting) && contract.Signer is { } signer)
            {
                var refund = contract.Targets.Count == 0 ? contract.Before : contract.Targets
                    .Select((t, i) => t.State == WGVgTargetState.Done ? 0
                        : WGVgContractRules.Share(contract.Before, i, contract.Targets.Count)).Sum();
                if (refund > 0)
                {
                    var error = Loc.GetString("wg-vg-contracts-error-cannot-repay", ("amount", refund));
                    if (BeginTransfer(contract, signer, new[] { contract.Client }, refund, 0, () =>
                        {
                            contract.Paid -= refund;
                            _take -= refund;
                        }, error) != null)
                        _adminLog.Add(LogType.Action, LogImpact.High, $"Viper contract #{contract.Id}: could not refund {refund} at shift end");
                }
            }

            foreach (var target in contract.Targets.Where(t => t.State is WGVgTargetState.Pending or WGVgTargetState.Review))
                target.State = WGVgTargetState.Gone;

            Hold(contract, contract.Due);
            if (contract.Due > 0)
                contract.Status = WGVgContractStatus.Owed;
            else
                Close(contract, WGVgCloseReason.Expired);
            Notify(contract.Client, Loc.GetString("wg-vg-contracts-notify-expired", ("id", contract.Id)));
            PushAll();
        }
    }

    /// <summary>Only the client may accept or release an unverified share.</summary>
    public string? Review(EntityUid mob, int id, int index, bool accept)
    {
        if (!TryLive(id, out var contract) || contract.Client != _holders.HolderOf(mob)
            || contract.Status != WGVgContractStatus.Active || index < 0 || index >= contract.Targets.Count
            || contract.Targets[index] is not { State: WGVgTargetState.Review } target)
            return NoContract;

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(mob):player} reviewed {target.Name} on Viper contract #{id}, accepted: {accept}");
        target.State = WGVgTargetState.Pending;
        if (accept)
            TargetDone(contract, target);
        else
            TargetGone(contract, target);
        return null;
    }
}

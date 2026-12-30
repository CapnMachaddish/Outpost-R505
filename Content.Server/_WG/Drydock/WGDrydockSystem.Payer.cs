using Content.Server._WG.BankLedger;
using Content.Server.Database;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Whose money a drydock job is: a character's, not the body's they paid from, which another player may take over, nor
/// whichever character the player plays by then.
/// </summary>
public sealed partial class WGDrydockSystem
{
    private static readonly TimeSpan RefundRetryInterval = TimeSpan.FromSeconds(1);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>Refunds waiting for the bank. They outlive their job, and the round.</summary>
    private readonly List<OwedRefund> _owedRefunds = new();
    private TimeSpan _nextRefundTry;

    private sealed record OwedRefund(WGDrydockJobComponent Job, NetUserId User, int Slot, string Name, int Amount);

    /// <summary>The player in a body, or null.</summary>
    private NetUserId? PlayerOf(EntityUid? body)
    {
        return CompOrNull<ActorComponent>(body)?.PlayerSession.UserId;
    }

    /// <summary>The character a player's payments come from now, or null.</summary>
    public (int Slot, string Name)? CharacterOf(NetUserId? user)
    {
        return user is { } id
            && _prefs.TryGetCachedPreferences(id, out var prefs)
            && prefs.Characters.GetValueOrDefault(prefs.SelectedCharacterIndex) is HumanoidCharacterProfile profile
            ? (prefs.SelectedCharacterIndex, profile.Name)
            : null;
    }

    /// <summary>The body a booking is charged to: the cyborg its AI has gone out in, else whoever booked.</summary>
    private EntityUid PayingBody(WGDrydockBookingComponent booking) => _stationAi.WGBodyOf(booking.Payer);

    /// <summary>
    /// Banks a refund to the character that paid, whatever its player is doing now. While a V.NET payment of that player is
    /// being saved the bank takes nothing, so the refund waits for it. It is lost if that character is gone, its player is
    /// offline or deposits are off. What is not paid is noted on the job.
    /// </summary>
    public WGDrydockRefund RefundPayer(WGDrydockJobComponent job, int amount)
    {
        var refund = job.PayerUser is { } user && job.PayerCharacter is { } paid
            ? new OwedRefund(job, user, paid.Slot, paid.Name, amount)
            : null;

        var result = refund == null ? WGDrydockRefund.Lost : PayRefund(refund) ?? WGDrydockRefund.Lost;
        if (result == WGDrydockRefund.Waiting)
        {
            _owedRefunds.Add(refund!);
            job.RefundWaiting += amount;
        }
        else if (result == WGDrydockRefund.Lost)
        {
            job.RefundLost += amount;
        }

        return result;
    }

    /// <summary>Tries the refunds that wait for the bank again. One whose player has left meanwhile waits for their return.</summary>
    private void UpdateRefunds(TimeSpan curTime)
    {
        if (_owedRefunds.Count == 0 || curTime < _nextRefundTry)
            return;

        _nextRefundTry = curTime + RefundRetryInterval;
        foreach (var refund in _owedRefunds.ToArray())
        {
            var result = PayRefund(refund);
            if (result is null or WGDrydockRefund.Waiting)
                continue;

            _owedRefunds.Remove(refund);
            refund.Job.RefundWaiting -= refund.Amount;
            if (result != WGDrydockRefund.Lost)
                continue;

            refund.Job.RefundLost += refund.Amount;
            Log.Warning($"A drydock refund of {refund.Amount} to {refund.Name} of user {refund.User} could not be paid.");
        }
    }

    /// <summary>Pays a refund into its character's account. Null if nothing can be paid to that player at the moment.</summary>
    private WGDrydockRefund? PayRefund(OwedRefund refund)
    {
        if (!_cfg.GetCVar(MonoCVars.DepositEnabled)
            || !_player.TryGetSessionById(refund.User, out var session)
            || !_prefs.TryGetCachedPreferences(refund.User, out var prefs)
            || !_userDb.IsLoadComplete(session))
            return null;

        if (!prefs.Characters.TryGetValue(refund.Slot, out var character)
            || character is not HumanoidCharacterProfile profile
            || profile.Name != refund.Name)
            return WGDrydockRefund.Lost;

        if (_bank.ViperPaymentPending(refund.User))
            return WGDrydockRefund.Waiting;

        using var ledgerReason = EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Refund, Loc.GetString("wg-bank-ledger-note-drydock"));

        // The body's own deposit keeps the balance it shows in step.
        var paid = prefs.SelectedCharacterIndex == refund.Slot && session.AttachedEntity is { } body && HasComp<BankAccountComponent>(body)
            ? _bank.TryBankDeposit(body, refund.Amount, false)
            : _bank.TryBankDeposit(session, prefs, profile, refund.Amount, out _);
        return paid ? WGDrydockRefund.Paid : WGDrydockRefund.Lost;
    }

    /// <summary>A job's closing message with what its payer hasn't got back, if anything, after it.</summary>
    private string WithUnpaid(WGDrydockJobComponent job, string message)
    {
        if (job.RefundWaiting > 0)
            message = $"{message} {Loc.GetString("drydock-refund-waiting", ("amount", job.RefundWaiting))}";
        if (job.RefundLost > 0)
            message = $"{message} {Loc.GetString("drydock-refund-lost", ("amount", job.RefundLost))}";
        return message;
    }
}

/// <summary>What became of a drydock refund.</summary>
public enum WGDrydockRefund : byte
{
    /// <summary>It is in the account.</summary>
    Paid,

    /// <summary>The bank is busy with another payment of that player; it is tried again.</summary>
    Waiting,

    /// <summary>It can't be paid.</summary>
    Lost,
}

using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Mentors;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.Server._WG.Mentors;

/// <summary>
/// The roster's own changes: suspension while banned and its lifting once the ban is over, inactivity, resigning and
/// reactivating, promotion, staff notes, and re-reading rows the panel wrote.
/// </summary>
public sealed partial class WGMentorSystem
{
    private void InitializeUpkeep()
    {
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        _ = SweepAsync();
    }

    /// <summary>Whether a player has a server ban or a mentor ban in force, and its reason and end.</summary>
    public async Task<(bool Banned, bool MentorBan, string Reason, DateTime? Until)> BanStateAsync(NetUserId user)
    {
        if (await _db.GetServerBanAsync(null, user, null, null) is { } ban)
            return (true, false, ban.Reason, ban.ExpirationTime?.UtcDateTime);

        var mentorBan = MentorBanInForce(await RoleBansAsync(user, includeUnbanned: false), DateTimeOffset.UtcNow);
        return mentorBan == null
            ? (false, false, "", null)
            : (true, true, mentorBan.Reason, mentorBan.ExpirationTime?.UtcDateTime);
    }

    /// <summary>The mentor ban in force that lasts longest, or null.</summary>
    public static ServerRoleBanDef? MentorBanInForce(IEnumerable<ServerRoleBanDef> bans, DateTimeOffset now)
    {
        return bans
            .Where(b => b.Role == MentorBans.MentorRole
                        && b.Unban == null
                        && (b.ExpirationTime == null || b.ExpirationTime > now))
            .MaxBy(b => b.ExpirationTime ?? DateTimeOffset.MaxValue);
    }

    /// <summary>
    /// A player's role bans: those on their user id, and those placed on their address or hardware id alone (from
    /// their connection, or their last one when offline). A ban on another player who shares the address isn't theirs.
    /// </summary>
    public async Task<List<ServerRoleBanDef>> RoleBansAsync(NetUserId user, bool includeUnbanned)
    {
        IPAddress? address = null;
        ImmutableArray<byte>? hwId = null;
        ImmutableArray<ImmutableArray<byte>>? modernHwIds = null;
        if (_players.TryGetSessionById(user, out var session) && session.Status != SessionStatus.Disconnected)
        {
            address = session.Channel.RemoteEndPoint.Address;
            var data = session.Channel.UserData;
            hwId = data.HWId.IsDefaultOrEmpty ? null : data.HWId;
            modernHwIds = data.ModernHWIds.IsDefault ? null : data.ModernHWIds;
        }
        else if (await _db.GetPlayerRecordByUserId(user) is { } record)
        {
            address = record.LastSeenAddress;
            hwId = record.HWId is { Type: HwidType.Legacy } legacy ? legacy.Hwid : null;
            modernHwIds = record.HWId is { Type: HwidType.Modern } modern ? ImmutableArray.Create(modern.Hwid) : null;
        }

        var bans = await _db.GetServerRoleBansAsync(address, user, hwId, modernHwIds, includeUnbanned);
        return bans.Where(b => b.UserId == null || b.UserId == user).ToList();
    }

    /// <summary>A mentor or Mentor Help ban was just placed: a mentor ban suspends the mentor and tells them. Called by the ban manager.</summary>
    public void OnMentorRoleBan(NetUserId user, string role, DateTimeOffset? until, string reason)
    {
        if (role != MentorBans.MentorRole)
            return;

        _ = Guard(async () =>
        {
            if (!await SuspendForBanAsync(user, mentorBan: true, reason, notify: false))
                return;

            Notify(user, until == null
                ? Loc.GetString("wg-mentor-banned-permanent", ("reason", reason))
                : Loc.GetString("wg-mentor-banned", ("until", MentorRows.Utc(until.Value.UtcDateTime)), ("reason", reason)));
        });
    }

    /// <summary>Suspends an active mentor for a server ban or a mentor ban. False when they weren't active.</summary>
    public Task<bool> SuspendForBanAsync(NetUserId user, bool mentorBan, string reason, bool notify = true)
    {
        return Serialized(user, () => SetStateCore(user, null, MentorRows.StateActive, MentorRows.StateSuspended,
            mentorBan ? MentorRows.HistorySuspendedMentorBan : MentorRows.HistorySuspendedBan, reason,
            notify ? "wg-mentor-suspended" : null));
    }

    /// <summary>
    /// Makes a mentor suspended for a ban active again once no server ban or mentor ban is in force. False when they
    /// weren't suspended for a ban, or still are banned.
    /// </summary>
    public Task<bool> LiftEndedSuspensionAsync(NetUserId user)
    {
        return Serialized(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row == null || row.State != MentorRows.StateSuspended || !MentorRows.SuspendedByBan(row))
                return false;

            return await RestoreCore(user, null, null, what: MentorRows.HistoryBanEnded) != null;
        });
    }

    /// <summary>Marks an active mentor inactive after a long absence (D14).</summary>
    public Task<bool> MarkInactiveAsync(NetUserId user)
    {
        var days = _cfg.GetCVar(MentorCVars.InactiveDays);
        return Serialized(user, async () =>
        {
            var changed = await SetStateCore(user, null, MentorRows.StateActive, MentorRows.StateInactive,
                MentorRows.StateInactive, null, null);

            if (changed)
                Notify(user, Loc.GetString("wg-mentor-inactive", ("days", days)));

            return changed;
        });
    }

    /// <summary>The player leaves the roster themselves. False when they weren't on it.</summary>
    public Task<bool> ResignAsync(NetUserId user)
    {
        return Serialized(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row == null || !MentorRows.OnRoster(row))
                return false;

            var suspended = row.State == MentorRows.StateSuspended;
            row.State = MentorRows.StateResigned;
            MentorRows.AddHistory(row, DateTime.UtcNow, user.UserId, MentorRows.StateResigned);
            await _db.SaveMentorAsync(row);

            _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
                $"Mentor roster: {Who(user):player} resigned as a mentor{(suspended ? " while suspended" : "")}");
            Notify(user, Loc.GetString("wg-mentor-resigned"));
            Commit(user, row);
            return true;
        });
    }

    /// <summary>
    /// Staff testing: deletes the player's row, so they leave the roster with no history, resignation or reapply
    /// wait. False when they had no row.
    /// </summary>
    public Task<bool> RemoveForTestAsync(NetUserId user)
    {
        return Serialized(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row == null || !await _db.DeleteMentorAsync(user.UserId))
                return false;

            _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
                $"{Name(user)} left the mentor roster through staff testing; their row ({row.State}, {row.Tier}) was deleted");
            Commit(user, null);
            return true;
        });
    }

    /// <summary>An inactive mentor comes back themselves. Suspended ones need staff. False when they weren't inactive.</summary>
    public Task<bool> ReactivateAsync(NetUserId user)
    {
        return Serialized(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row == null || row.State != MentorRows.StateInactive)
                return false;

            row.State = MentorRows.StateActive;
            row.LastActiveAt = DateTime.UtcNow;
            MentorRows.AddHistory(row, row.LastActiveAt, user.UserId, MentorRows.HistoryReactivated);
            await _db.SaveMentorAsync(row);

            _adminLog.Add(LogType.WGMentor, LogImpact.Low, $"Mentor roster: {Who(user):player} reactivated as a mentor");
            Notify(user, Loc.GetString("wg-mentor-restored"));
            Commit(user, row);
            return true;
        });
    }

    /// <summary>Replaces the staff notes on a roster row. False when the player has no row.</summary>
    public Task<bool> SetNotesAsync(NetUserId user, string notes, NetUserId? actor)
    {
        return Serialized(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row == null)
                return false;

            var old = row.StaffNotes;
            row.StaffNotes = notes;
            await _db.SaveMentorAsync(row);
            _adminLog.Add(LogType.WGMentor, LogImpact.Low,
                $"Mentor roster: {Who(actor):actor} changed the mentor notes of {Who(user):player} from \"{old}\" to \"{notes}\"");
            Commit(user, row);
            return true;
        });
    }

    /// <summary>Re-reads rows written outside the game, for connected players; every connected player when null.</summary>
    public async Task<int> RefreshAsync(IReadOnlyCollection<Guid>? users)
    {
        var targets = (users ?? _players.Sessions.Select(s => s.UserId.UserId).ToList())
            .Select(u => new NetUserId(u))
            .Where(u => _players.TryGetSessionById(u, out _))
            .ToList();

        foreach (var user in targets)
        {
            await Serialized(user, async () =>
            {
                Commit(user, await _db.GetMentorAsync(user.UserId));
                return true;
            });
        }

        return targets.Count;
    }

    /// <summary>
    /// Promotes a Trainee to Mentor once they have the resolved tickets, the rating share and the days (D3), all
    /// counted from when they last became a Trainee, so a Staff demotion starts the count again. Run after each of
    /// their tickets is resolved or rated, and for every Trainee in the round-start sweep.
    /// </summary>
    public Task CheckPromotionAsync(NetUserId user)
    {
        if (_active.TryGetValue(user, out var cached) && MentorRows.TierFromDb(cached.Tier) != MentorTier.Trainee)
            return Task.CompletedTask;

        return Guard(() => Serialized(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row == null || row.State != MentorRows.StateActive || MentorRows.TierFromDb(row.Tier) != MentorTier.Trainee)
                return false;

            var now = DateTime.UtcNow;
            var since = MentorRows.TraineeSince(row);
            var (resolved, rated, helpful) = await _db.GetMentorCreditAsync(user.UserId, since);
            if (!MentorEligibility.Promotable(resolved, rated, helpful, now - since,
                    _cfg.GetCVar(MentorCVars.PromoteTickets),
                    _cfg.GetCVar(MentorCVars.PromoteRating),
                    _cfg.GetCVar(MentorCVars.PromoteDays)))
            {
                return false;
            }

            row.Tier = MentorRows.TierToDb(MentorTier.Mentor);
            row.PromotedAt = now;
            MentorRows.AddHistory(row, now, null, MentorRows.HistoryPromoted);
            await _db.SaveMentorAsync(row);

            _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
                $"Mentor roster: {Who(user):player} was promoted to Mentor: {resolved} resolved, {helpful} of {rated} rated helpful");
            Notify(user, Loc.GetString("wg-mentor-promoted"));
            Commit(user, row);
            return true;
        }));
    }

    /// <summary>
    /// On connect: an active mentor away too long goes inactive, a banned one is suspended, one suspended for a ban
    /// that has ended is made active again, an inactive one is reminded.
    /// </summary>
    private async Task CheckOnConnectAsync(NetUserId user, WolfgateMentor row, DateTime lastActive)
    {
        switch (row.State)
        {
            case MentorRows.StateInactive:
                Notify(user, Loc.GetString("wg-mentor-page-inactive"));
                return;

            case MentorRows.StateSuspended:
                if (MentorRows.SuspendedByBan(row) && !(await BanStateAsync(user)).Banned)
                    await LiftEndedSuspensionAsync(user);
                return;

            case MentorRows.StateActive:
                break;

            default:
                return;
        }

        if (DateTime.UtcNow - lastActive > TimeSpan.FromDays(_cfg.GetCVar(MentorCVars.InactiveDays)))
        {
            await MarkInactiveAsync(user);
            return;
        }

        var ban = await BanStateAsync(user);
        if (ban.Banned)
            await SuspendForBanAsync(user, ban.MentorBan, ban.Reason);
    }

    /// <summary>
    /// At round start: active mentors away too long go inactive, banned ones are suspended, Trainees who earned it
    /// are promoted, and those suspended for a ban that has ended are made active again.
    /// </summary>
    private async Task SweepAsync()
    {
        try
        {
            var cutoff = DateTime.UtcNow - TimeSpan.FromDays(_cfg.GetCVar(MentorCVars.InactiveDays));
            foreach (var row in await _db.GetMentorsAsync())
            {
                var user = new NetUserId(row.UserId);
                if (row.State == MentorRows.StateSuspended)
                {
                    if (MentorRows.SuspendedByBan(row) && !(await BanStateAsync(user)).Banned)
                        await LiftEndedSuspensionAsync(user);

                    continue;
                }

                if (row.State != MentorRows.StateActive)
                    continue;

                if (row.LastActiveAt < cutoff && !_players.TryGetSessionById(user, out _))
                {
                    await MarkInactiveAsync(user);
                    continue;
                }

                var ban = await BanStateAsync(user);
                if (ban.Banned)
                {
                    await SuspendForBanAsync(user, ban.MentorBan, ban.Reason);
                    continue;
                }

                if (MentorRows.TierFromDb(row.Tier) == MentorTier.Trainee)
                    await CheckPromotionAsync(user);
            }
        }
        catch (Exception e)
        {
            Log.Error($"The mentor roster sweep failed: {e}");
        }
    }

    private async Task<bool> SetStateCore(NetUserId user, NetUserId? actor, string from, string to, string what,
        string? reason, string? notice)
    {
        var row = await _db.GetMentorAsync(user.UserId);
        if (row == null || row.State != from)
            return false;

        row.State = to;
        MentorRows.AddHistory(row, DateTime.UtcNow, actor?.UserId, what, reason);
        await _db.SaveMentorAsync(row);

        _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
            $"Mentor roster: {Who(actor):actor} set the mentor {Who(user):player} {to} ({what}){(reason != null ? $": {reason}" : "")}");
        if (notice != null)
            Notify(user, Loc.GetString(notice));

        Commit(user, row);
        return true;
    }

    /// <summary>Runs background roster work and logs a failure instead of dropping it.</summary>
    private async Task Guard(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            Log.Error($"Mentor roster work failed: {e}");
        }
    }
}

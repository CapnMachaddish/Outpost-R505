using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Server.Symphony;
using Content.Shared._WG.Mentors;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Mentors;

/// <summary>
/// Becoming a mentor: the Mentoring page's state, the 100 h notice, applying under the server's mode (auto, review,
/// hybrid), reviews by staff and Senior Mentors, withdrawing, resigning, reactivating, linking Discord, and the
/// Staff Testing join and leave.
/// </summary>
public sealed partial class WGMentorApplicationSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGMentorSystem _mentors = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private IGameTiming _timing = default!;

    public const string StatePending = "pending";
    public const string StateApproved = "approved";
    public const string StateAutoApproved = "auto_approved";
    public const string StateDenied = "denied";
    public const string StateWithdrawn = "withdrawn";

    /// <summary>How long a built page is sent again instead of read again from the database.</summary>
    private static readonly TimeSpan PageCacheTime = TimeSpan.FromSeconds(5);

    /// <summary>How often one player may ask for a Discord link, which opens its own database connection.</summary>
    private static readonly TimeSpan LinkCooldown = TimeSpan.FromSeconds(10);

    /// <summary>How long after a review a player who was away is still told how it went when they connect.</summary>
    private static readonly TimeSpan ReviewNoticeWindow = TimeSpan.FromDays(30);

    /// <summary>Raised on the main thread when the pending applications change, for the staff tab.</summary>
    public event Action? ApplicationsChanged;

    private readonly Dictionary<NetUserId, (TimeSpan At, WGMentorPageStateEvent State)> _pageCache = new();
    private readonly Dictionary<NetUserId, int> _pageGenerations = new();
    private readonly HashSet<NetUserId> _building = new();
    private readonly HashSet<NetUserId> _acting = new();
    private readonly Dictionary<NetUserId, TimeSpan> _linkAt = new();
    private readonly Dictionary<NetUserId, SemaphoreSlim> _gates = new();
    private string? _warnedMode;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorPageRequestEvent>(OnPageRequest);
        SubscribeNetworkEvent<WGMentorApplyEvent>((ev, args) => Act(args.SenderSession, () => ApplyAsync(args.SenderSession, ev)));
        SubscribeNetworkEvent<WGMentorPageActionEvent>((ev, args) => Act(args.SenderSession, () => ActAsync(args.SenderSession, ev)));
        SubscribeLocalEvent<RoundStartedEvent>(_ => CheckNotices());
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        _mentors.StatusChanged += OnMentorStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        _mentors.StatusChanged -= OnMentorStatusChanged;
    }

    #region Page

    /// <summary>Works out where a player stands: their roster state, or what stops them applying.</summary>
    public async Task<WGMentorPageStateEvent> BuildPageAsync(NetUserId user, ICommonSession? session)
    {
        var state = new WGMentorPageStateEvent
        {
            NeededHours = _cfg.GetCVar(MentorCVars.MinHours),
            CleanDays = _cfg.GetCVar(MentorCVars.CleanDays),
            ReapplyDays = _cfg.GetCVar(MentorCVars.ReapplyDays),
        };

        if (!_cfg.GetCVar(MentorCVars.Enabled))
        {
            state.Status = MentorPageStatus.Disabled;
            return state;
        }

        var row = await _db.GetMentorAsync(user.UserId);

        // A suspension whose ban is over lifts here too, so the page never shows one that has ended.
        if (row is { State: MentorRows.StateSuspended } && MentorRows.SuspendedByBan(row)
            && !(await _mentors.BanStateAsync(user)).Banned)
        {
            await _mentors.LiftEndedSuspensionAsync(user);
            row = await _db.GetMentorAsync(user.UserId);
        }

        if (row != null && MentorRows.OnRoster(row))
        {
            state.Tier = MentorRows.TierFromDb(row.Tier);
            state.Status = row.State switch
            {
                MentorRows.StateInactive => MentorPageStatus.Inactive,
                MentorRows.StateSuspended => MentorPageStatus.Suspended,
                _ => MentorPageStatus.Active,
            };

            if (state.Status == MentorPageStatus.Suspended)
            {
                var ban = await _mentors.BanStateAsync(user);
                state.SuspensionBanActive = ban.Banned;
                state.SuspensionUntil = ban.Until;
            }
        }
        else
        {
            var record = await GatherAsync(user, session, row);
            state.Hours = (float) record.Playtime.TotalHours;
            if (record.HasPending)
            {
                state.Status = MentorPageStatus.Pending;
            }
            else
            {
                state.Status = MentorPageStatus.Apply;
                var result = MentorEligibility.Check(record, state.NeededHours, DateTime.UtcNow);
                state.Blocks = result.Blocks;
                state.MentorBanUntil = record.MentorBanUntil;
                state.ReapplyAfter = record.ReapplyAfter;
                state.DenialReason = record.DenialReason;
            }
        }

        state.Discord = await DiscordStateAsync(user);
        state.StaffBypass = session != null && _admin.HasAdminFlag(session, AdminFlags.Moderator);
        return state;
    }

    /// <summary>A page request: the cached page when it is fresh, else one build at a time per player.</summary>
    private void OnPageRequest(WGMentorPageRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_pageCache.TryGetValue(session.UserId, out var cached) && _timing.RealTime - cached.At < PageCacheTime)
        {
            RaiseNetworkEvent(cached.State, session);
            return;
        }

        if (!_building.Add(session.UserId))
            return;

        _ = Guard(async () =>
        {
            try
            {
                await SendPageAsync(session);
            }
            finally
            {
                _building.Remove(session.UserId);
            }
        });
    }

    /// <summary>
    /// Builds and sends the page. When something changed for the player while it was being built (the build itself
    /// may lift an ended suspension), it builds once more rather than send the older state.
    /// </summary>
    private async Task SendPageAsync(ICommonSession session)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var generation = _pageGenerations.GetValueOrDefault(session.UserId);
            var state = await BuildPageAsync(session.UserId, session);
            if (session.Status == SessionStatus.Disconnected)
                return;

            if (_pageGenerations.GetValueOrDefault(session.UserId) != generation)
                continue;

            _pageCache[session.UserId] = (_timing.RealTime, state);
            RaiseNetworkEvent(state, session);
            return;
        }
    }

    /// <summary>Drops the player's cached page after a change; a build already running won't send its older state.</summary>
    private void PageChanged(NetUserId user)
    {
        _pageCache.Remove(user);
        _pageGenerations[user] = _pageGenerations.GetValueOrDefault(user) + 1;
    }

    /// <summary>Sends a connected player their page again after something changed for them.</summary>
    private async Task RefreshPageAsync(NetUserId user)
    {
        PageChanged(user);
        if (_players.TryGetSessionById(user, out var session) && session.Status != SessionStatus.Disconnected)
            await SendPageAsync(session);
    }

    private void OnMentorStatusChanged(ICommonSession session)
    {
        PageChanged(session.UserId);
    }

    private async Task<MentorDiscordState> DiscordStateAsync(NetUserId user)
    {
        if (_cfg.GetCVar(CCVars.SymphonyUrl).Trim().Length == 0)
            return MentorDiscordState.Unavailable;

        try
        {
            return await SymphonyLinkTickets.IsLinkedAsync(_cfg, user) switch
            {
                true => MentorDiscordState.Linked,
                false => MentorDiscordState.Unlinked,
                null => MentorDiscordState.Unavailable,
            };
        }
        catch (Exception e)
        {
            Log.Warning($"Could not read the Discord link of {user}: {e.Message}");
            return MentorDiscordState.Unavailable;
        }
    }

    /// <summary>
    /// Everything the application checks look at, from the database (and the live playtime when online). The
    /// caller passes the player's roster row, which it has already read.
    /// </summary>
    public async Task<MentorRecord> GatherAsync(NetUserId user, ICommonSession? session, WolfgateMentor? row)
    {
        var now = DateTime.UtcNow;
        var nowOffset = DateTimeOffset.UtcNow;
        var cutoff = now - TimeSpan.FromDays(_cfg.GetCVar(MentorCVars.CleanDays));
        var record = new MentorRecord();

        if (session != null && _playTime.TryGetTrackerTime(session, PlayTimeTrackingShared.TrackerOverall, out var live))
        {
            record.Playtime = live.Value;
        }
        else
        {
            record.Playtime = (await _db.GetPlayTimes(user.UserId))
                .Find(p => p.Tracker == PlayTimeTrackingShared.TrackerOverall)?.TimeSpent ?? TimeSpan.Zero;
        }

        // Bans: one query each for server and role bans, past ones included, then sorted here.
        var serverBans = await _db.GetServerBansAsync(null, user, null, null, true);
        var roleBans = await _mentors.RoleBansAsync(user, includeUnbanned: true);

        bool InForce(DateTimeOffset? expires, bool pardoned) => !pardoned && (expires == null || expires > nowOffset);

        record.ActiveBan = serverBans.Any(b => InForce(b.ExpirationTime, b.Unban != null))
                           || roleBans.Any(b => b.Role != MentorBans.MentorRole && InForce(b.ExpirationTime, b.Unban != null));

        var mentorBan = WGMentorSystem.MentorBanInForce(roleBans, nowOffset);
        record.MentorBanned = mentorBan != null;
        record.MentorBanUntil = mentorBan?.ExpirationTime?.UtcDateTime;

        var windows = serverBans
            .Select(b => (b.BanTime, b.ExpirationTime, Unban: b.Unban?.UnbanTime))
            // Role bans placed together, as a department ban is, count once.
            .Concat(roleBans.DistinctBy(b => b.BanTime).Select(b => (b.BanTime, b.ExpirationTime, Unban: b.Unban?.UnbanTime)));

        foreach (var (banned, expires, unban) in windows)
        {
            switch (MentorEligibility.InWindow(banned.UtcDateTime, expires?.UtcDateTime, unban?.UtcDateTime, cutoff))
            {
                case MentorBanInWindow.Counts:
                    record.RecentBans++;
                    break;
                case MentorBanInWindow.Pardoned:
                    record.PardonedBans++;
                    break;
            }
        }

        // Notes. A secret note is never shown to the player, so it never blocks: it only sends the application to staff.
        foreach (var remark in await _db.GetAllAdminRemarks(user.UserId))
        {
            if (remark is not AdminNoteRecord note
                || note.Deleted
                || note.Severity < NoteSeverity.Minor
                || note.CreatedAt.UtcDateTime < cutoff)
            {
                continue;
            }

            if (note.Secret)
                record.SecretNotes++;
            else if (note.Severity >= NoteSeverity.Medium)
                record.SeriousNotes++;
            else
                record.MinorNotes++;
        }

        var reapplyDays = TimeSpan.FromDays(_cfg.GetCVar(MentorCVars.ReapplyDays));
        if (row != null && row.State is MentorRows.StateRevoked or MentorRows.StateResigned)
        {
            record.RevokedBefore = row.State == MentorRows.StateRevoked;
            record.ResignedWhileSuspended = row.State == MentorRows.StateResigned && MentorRows.ResignedWhileSuspended(row);
            if (MentorRows.LastEntryTime(row, row.State) is { } left)
                record.ReapplyAfter = left + reapplyDays;
        }

        if (row != null && MentorRows.History(row).Any(e => e.What == MentorRows.StateRevoked))
            record.RevokedBefore = true;

        var applications = await _db.GetMentorApplicationsAsync(null, user.UserId);
        record.HasPending = applications.Any(a => a.State == StatePending);

        var denied = applications.Where(a => a.State == StateDenied).Select(a => a.ReapplyAfter).Max();
        if (denied > record.ReapplyAfter || record.ReapplyAfter == null)
            record.ReapplyAfter = denied;

        // Newest first: the reason shows only while the denial is the last word on their applications.
        if (applications.FirstOrDefault() is { State: StateDenied } last)
            record.DenialReason = last.Reason;

        return record;
    }

    #endregion

    #region Applying

    private async Task ApplyAsync(ICommonSession session, WGMentorApplyEvent ev)
    {
        var refusal = await ApplyCoreAsync(session.UserId, session, ev.Answers, ev.AgreedToCode);
        if (refusal != null)
            _chat.DispatchServerMessage(session, refusal);

        await RefreshPageAsync(session.UserId);
    }

    /// <summary>
    /// Takes an application: checks it, stores it, and grants Trainee at once or queues it by the server's mode.
    /// One at a time per player. Returns a refusal to show the player, or null when it went in.
    /// </summary>
    public async Task<string?> ApplyCoreAsync(NetUserId user, ICommonSession? session, Dictionary<string, string> answers, bool agreed)
    {
        if (!_cfg.GetCVar(MentorCVars.Enabled) || !agreed)
            return null;

        return await Gated<string?>(user, async () =>
        {
            var row = await _db.GetMentorAsync(user.UserId);
            if (row != null && MentorRows.OnRoster(row))
                return null;

            var record = await GatherAsync(user, session, row);
            if (record.HasPending)
                return Loc.GetString("wg-mentor-page-pending");

            // A Moderator may apply past the requirements to test the flow; the flag is read here, never from the client.
            var result = MentorEligibility.Check(record, _cfg.GetCVar(MentorCVars.MinHours), DateTime.UtcNow);
            var skipped = !result.CanApply && session != null && _admin.HasAdminFlag(session, AdminFlags.Moderator);
            if (!result.CanApply && !skipped)
                return BlockText(result.Blocks[0], record);

            var clean = new Dictionary<string, string>();
            foreach (var id in MentorForm.Questions)
            {
                if (!answers.TryGetValue(id, out var text) || string.IsNullOrWhiteSpace(text))
                    continue;

                text = text.Trim();
                clean[id] = text.Length > MentorForm.MaxAnswerLength ? text[..MentorForm.MaxAnswerLength] : text;
            }

            if (MentorForm.Required.Any(id => !clean.ContainsKey(id)))
                return Loc.GetString("wg-mentor-page-answers-needed");

            // Past the requirements, a Staff tester is judged as a player who met them: on their concerns alone.
            var mode = Mode();
            var spotless = skipped ? result.Concerns.Count == 0 : result.Spotless;
            var auto = mode == "auto" || mode == "hybrid" && spotless;

            var application = new WolfgateMentorApplication
            {
                UserId = user.UserId,
                CreatedAt = DateTime.UtcNow,
                PlaytimeMinutes = (int) record.Playtime.TotalMinutes,
                Answers = JsonSerializer.Serialize(clean),
                RecordSummary = MentorEligibility.Summary(record, result, skipped),
                State = auto ? StateAutoApproved : StatePending,
                ReviewedAt = auto ? DateTime.UtcNow : null,
            };

            var applicationId = await _db.AddMentorApplicationAsync(application);
            _adminLog.Add(LogType.WGMentor, LogImpact.Low,
                $"Mentor roster: {Who(user, session):player} applied to be a mentor (#{applicationId}, {(auto ? "approved at once" : "queued")})");
            if (skipped)
            {
                _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
                    $"Mentor roster: {Who(user, session):player} skipped the mentor requirements ({string.Join(", ", result.Blocks.Select(b => MentorEligibility.Code(b)))}) on application #{applicationId} as a Staff tester");
            }

            if (auto)
            {
                await _mentors.GrantAsync(user, MentorTier.Trainee, null, MentorRows.SourceAuto, notify: false);
                Notify(user, Loc.GetString("wg-mentor-app-auto"));
            }
            else
            {
                Notify(user, Loc.GetString("wg-mentor-app-queued"));
                ApplicationsChanged?.Invoke();
            }

            return null;
        });
    }

    /// <summary>The application mode; anything but auto or review is hybrid, with a warning for a value it doesn't know.</summary>
    private string Mode()
    {
        var mode = _cfg.GetCVar(MentorCVars.ApplicationMode).Trim().ToLowerInvariant();
        if (mode is "auto" or "review" or "hybrid")
            return mode;

        if (_warnedMode != mode)
        {
            _warnedMode = mode;
            Log.Warning($"{MentorCVars.ApplicationMode.Name} is \"{mode}\", which isn't auto, review or hybrid; treating it as hybrid.");
        }

        return "hybrid";
    }

    /// <summary>Whether a player may review applications: staff with Moderator, or a connected Senior Mentor.</summary>
    public bool CanReview(ICommonSession session)
    {
        return _admin.HasAdminFlag(session, AdminFlags.Moderator)
               || _mentors.GetTier(session.UserId) == MentorTier.Senior;
    }

    /// <summary>
    /// Approves or denies a pending application. Returns a problem to show the reviewer, or null.
    /// </summary>
    /// <param name="actor">The reviewer; null for the panel.</param>
    /// <param name="staff">Staff or the panel: may approve over concerns and set a wait above the default.</param>
    /// <param name="via">The panel user's name when the panel asked, for the admin log.</param>
    public async Task<string?> ReviewAsync(int id, bool approve, string reason, int reapplyDays, NetUserId? actor, bool staff,
        string? via = null)
    {
        var found = await _db.GetMentorApplicationAsync(id);
        if (found is not { State: StatePending })
            return Loc.GetString("wg-mentor-review-gone");

        var user = new NetUserId(found.UserId);
        if (actor == user)
            return Loc.GetString("wg-mentor-review-own");

        return await Gated(user, () => ReviewCoreAsync(found, user, approve, reason, reapplyDays, actor, staff, via));
    }

    private async Task<string?> ReviewCoreAsync(WolfgateMentorApplication application, NetUserId user, bool approve,
        string reason, int reapplyDays, NetUserId? actor, bool staff, string? via)
    {
        reason = reason.Trim();
        if (reason.Length > MentorReviewRules.MaxReasonLength)
            reason = reason[..MentorReviewRules.MaxReasonLength];

        if (!approve && reason.Length == 0)
            return Loc.GetString("wg-mentor-review-no-reason");

        var now = DateTime.UtcNow;
        var row = await _db.GetMentorAsync(user.UserId);
        if (row != null && MentorRows.OnRoster(row))
        {
            // Put on the roster another way since they applied: the application has nothing left to decide.
            await _db.CloseMentorApplicationsAsync(user.UserId, StateApproved, actor?.UserId, now);
            ApplicationsChanged?.Invoke();
            return Loc.GetString("wg-mentor-review-on-roster");
        }

        string notice;
        string logged;
        if (approve)
        {
            // The record shown is from when they applied; look again before granting. A Staff tester's application
            // went in past the requirements, so they don't stop it now either; a ban still stops the grant below.
            _players.TryGetSessionById(user, out var session);
            var record = await GatherAsync(user, session, row);
            var result = MentorEligibility.Check(record, _cfg.GetCVar(MentorCVars.MinHours), now);
            if (!result.CanApply && !StaffTested(application))
                return Loc.GetString("wg-mentor-review-blocked", ("reason", BlockText(result.Blocks[0], record)));

            if (!staff && (result.Concerns.Count > 0 || StoredConcerns(application).Count > 0))
                return Loc.GetString("wg-mentor-review-needs-staff");

            if (!await _db.ReviewMentorApplicationAsync(application.Id, StateApproved, actor?.UserId, now, null, null))
                return Loc.GetString("wg-mentor-review-gone");

            if (!await _mentors.GrantAsync(user, MentorTier.Trainee, actor, MentorRows.SourceStaff, notify: false))
                return Loc.GetString("wg-mentor-review-blocked", ("reason", Loc.GetString("wg-mentor-page-no-ban")));

            notice = Loc.GetString("wg-mentor-app-approved");
            logged = "approved";
        }
        else
        {
            var defaultDays = _cfg.GetCVar(MentorCVars.ReapplyDays);
            var maxDays = staff ? MentorReviewRules.MaxReapplyDays : Math.Max(1, defaultDays);
            var days = reapplyDays > 0 ? Math.Clamp(reapplyDays, 1, maxDays) : defaultDays;
            var reapplyAfter = now + TimeSpan.FromDays(days);

            if (!await _db.ReviewMentorApplicationAsync(application.Id, StateDenied, actor?.UserId, now, reason, reapplyAfter))
                return Loc.GetString("wg-mentor-review-gone");

            notice = Loc.GetString("wg-mentor-app-denied", ("reason", reason), ("date", MentorRows.Utc(reapplyAfter)));
            logged = $"denied (can reapply in {days} days)";
        }

        _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
            $"Mentor roster: {(via != null ? $"{via} (panel)" : Who(actor, null)):actor} {logged} the mentor application #{application.Id} of {Who(user, null):player}{(approve ? "" : $": {reason}")}");

        TellReview(user, application.Id, notice);
        ApplicationsChanged?.Invoke();
        await RefreshPageAsync(user);
        return null;
    }

    /// <summary>The concerns stored with an application when it was made.</summary>
    public static List<MentorConcernLine> StoredConcerns(WolfgateMentorApplication application)
    {
        try
        {
            return MentorEligibility.ReadConcerns(JsonNode.Parse(application.RecordSummary));
        }
        catch (JsonException)
        {
            return new List<MentorConcernLine>();
        }
    }

    /// <summary>Whether a Staff tester made the application past the requirements.</summary>
    public static bool StaffTested(WolfgateMentorApplication application)
    {
        try
        {
            return MentorEligibility.RequirementsSkipped(JsonNode.Parse(application.RecordSummary));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Takes back a player's application while it waits for review. False when nothing was waiting.</summary>
    public async Task<bool> WithdrawAsync(NetUserId user)
    {
        return await Gated<bool>(user, async () =>
        {
            var withdrawn = false;
            foreach (var application in await _db.GetMentorApplicationsAsync(StatePending, user.UserId))
            {
                withdrawn |= await _db.ReviewMentorApplicationAsync(application.Id, StateWithdrawn, user.UserId,
                    DateTime.UtcNow, null, null);
            }

            if (!withdrawn)
                return false;

            _adminLog.Add(LogType.WGMentor, LogImpact.Low, $"Mentor roster: {Who(user, null):player} withdrew their mentor application");
            Notify(user, Loc.GetString("wg-mentor-page-withdrawn"));
            ApplicationsChanged?.Invoke();
            return true;
        });
    }

    /// <summary>The player-facing reason an application can't go in.</summary>
    public string BlockText(MentorBlock block, MentorRecord record)
    {
        return block switch
        {
            MentorBlock.Hours => Loc.GetString("wg-mentor-page-no-hours", ("needed", _cfg.GetCVar(MentorCVars.MinHours))),
            MentorBlock.Ban => Loc.GetString("wg-mentor-page-no-ban"),
            MentorBlock.MentorBan => record.MentorBanUntil is { } until
                ? Loc.GetString("wg-mentor-page-no-mentor-ban", ("until", MentorRows.Utc(until)))
                : Loc.GetString("wg-mentor-page-no-mentor-ban-permanent"),
            MentorBlock.Record => Loc.GetString("wg-mentor-page-no-record", ("days", _cfg.GetCVar(MentorCVars.CleanDays))),
            _ => Loc.GetString("wg-mentor-page-no-reapply",
                ("date", MentorRows.Utc(record.ReapplyAfter ?? DateTime.UtcNow))),
        };
    }

    /// <summary>Runs application work for one player at a time: applying, reviewing and withdrawing.</summary>
    private async Task<T> Gated<T>(NetUserId user, Func<Task<T>> work)
    {
        if (!_gates.TryGetValue(user, out var gate))
            _gates[user] = gate = new SemaphoreSlim(1, 1);

        await gate.WaitAsync();
        try
        {
            return await work();
        }
        finally
        {
            gate.Release();
        }
    }

    #endregion

    #region Page actions

    /// <summary>Runs one page change per player at a time; a second press while the first runs is dropped.</summary>
    private void Act(ICommonSession session, Func<Task> work)
    {
        if (!_acting.Add(session.UserId))
            return;

        _ = Guard(async () =>
        {
            try
            {
                await work();
            }
            finally
            {
                _acting.Remove(session.UserId);
            }
        });
    }

    private async Task ActAsync(ICommonSession session, WGMentorPageActionEvent ev)
    {
        switch (ev.Action)
        {
            case MentorPageAction.Resign:
                await _mentors.ResignAsync(session.UserId);
                break;

            case MentorPageAction.Reactivate:
                var ban = await _mentors.BanStateAsync(session.UserId);
                if (ban.Banned)
                    _chat.DispatchServerMessage(session, Loc.GetString("wg-mentor-page-no-ban"));
                else
                    await _mentors.ReactivateAsync(session.UserId);
                break;

            case MentorPageAction.Withdraw:
                await WithdrawAsync(session.UserId);
                break;

            case MentorPageAction.LinkDiscord:
                await LinkDiscordAsync(session);
                return;

            case MentorPageAction.StaffJoin:
            case MentorPageAction.StaffLeave:
                // The flag is checked again here; the page only hides the section.
                if (!_admin.HasAdminFlag(session, AdminFlags.Moderator))
                    return;

                if (await StaffTestAsync(session, ev.Action, ev.Tier) is { } refusal)
                    _chat.DispatchServerMessage(session, refusal);
                break;
        }

        await RefreshPageAsync(session.UserId);
    }

    /// <summary>
    /// Staff testing for a Moderator: Join puts them on the roster at a tier at once, skipping the hours, record,
    /// Discord and the application, though a ban, mentor ban or suspension still stops it. Leave deletes their roster
    /// row and closes any application waiting, so nothing is left to show and they can apply again at once. Does
    /// nothing for anyone without Moderator. Returns what to tell them when it changed nothing, or null.
    /// </summary>
    public async Task<string?> StaffTestAsync(ICommonSession session, MentorPageAction action, MentorTier tier)
    {
        if (!_cfg.GetCVar(MentorCVars.Enabled) || !_admin.HasAdminFlag(session, AdminFlags.Moderator))
            return null;

        var user = session.UserId;
        switch (action)
        {
            case MentorPageAction.StaffJoin:
            {
                if (!Enum.IsDefined(tier))
                    return null;

                if (!await _mentors.GrantAsync(user, tier, user, MentorRows.SourceStaffTest, notify: false))
                {
                    return Loc.GetString((await _mentors.BanStateAsync(user)).Banned
                        ? "wg-mentor-page-staff-banned"
                        : "wg-mentor-page-staff-blocked");
                }

                _adminLog.Add(LogType.WGMentor, LogImpact.Medium,
                    $"{session.Name} joined the mentor roster as {MentorRows.TierToDb(tier)} through staff testing");
                ApplicationsChanged?.Invoke();
                return null;
            }

            case MentorPageAction.StaffLeave:
            {
                var closed = await Gated(user, () =>
                    _db.CloseMentorApplicationsAsync(user.UserId, StateWithdrawn, user.UserId, DateTime.UtcNow));
                var removed = await _mentors.RemoveForTestAsync(user);
                if (closed > 0)
                {
                    _adminLog.Add(LogType.WGMentor, LogImpact.Low,
                        $"{session.Name} closed their mentor application through staff testing");
                    ApplicationsChanged?.Invoke();
                }

                return closed == 0 && !removed ? Loc.GetString("wg-mentor-page-staff-nothing") : null;
            }

            default:
                return null;
        }
    }

    /// <summary>Mints or finds the panel's one-time link and sends it to the client to open.</summary>
    private async Task LinkDiscordAsync(ICommonSession session)
    {
        var baseUrl = _cfg.GetCVar(CCVars.SymphonyUrl).Trim().TrimEnd('/');
        if (baseUrl.Length == 0)
            return;

        var now = _timing.RealTime;
        if (_linkAt.TryGetValue(session.UserId, out var last) && now - last < LinkCooldown)
            return;

        _linkAt[session.UserId] = now;
        var (linked, ticket) = await SymphonyLinkTickets.GetOrMintAsync(_cfg, session.UserId);
        if (session.Status == SessionStatus.Disconnected)
            return;

        if (!linked && ticket is { } token)
            RaiseNetworkEvent(new WGMentorDiscordLinkEvent { Url = $"{baseUrl}/auth/start?ticket={token}" }, session);

        await RefreshPageAsync(session.UserId);
    }

    #endregion

    #region Notices

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        switch (args.NewStatus)
        {
            case SessionStatus.InGame:
                _ = Guard(() => CheckNoticeAsync(args.Session));
                _ = Guard(() => CheckReviewNoticeAsync(args.Session));
                break;

            case SessionStatus.Disconnected:
                _pageCache.Remove(args.Session.UserId);
                _linkAt.Remove(args.Session.UserId);
                break;
        }
    }

    private void CheckNotices()
    {
        foreach (var session in _players.Sessions.Where(s => s.Status == SessionStatus.InGame).ToList())
        {
            _ = Guard(() => CheckNoticeAsync(session));
        }
    }

    /// <summary>Once a player reaches the hours, tells them once that they have them (the client keeps the flag).</summary>
    private async Task CheckNoticeAsync(ICommonSession session)
    {
        if (!_cfg.GetCVar(MentorCVars.Enabled) || _netCfg.GetClientCVar(session.Channel, MentorCVars.EligibleNoticed))
            return;

        if (!_playTime.TryGetTrackerTime(session, PlayTimeTrackingShared.TrackerOverall, out var played)
            || played.Value < TimeSpan.FromHours(_cfg.GetCVar(MentorCVars.MinHours)))
        {
            return;
        }

        var row = await _db.GetMentorAsync(session.UserId.UserId);
        if (row != null || session.Status == SessionStatus.Disconnected)
            return;

        _chat.DispatchServerMessage(session,
            Loc.GetString("wg-mentor-page-eligible", ("hours", (int) played.Value.TotalHours)));
        RaiseNetworkEvent(new WGMentorEligibleNoticeEvent(), session);
    }

    /// <summary>Tells a connecting player how their application went when it was reviewed while they were away.</summary>
    private async Task CheckReviewNoticeAsync(ICommonSession session)
    {
        if (!_cfg.GetCVar(MentorCVars.Enabled))
            return;

        var seen = _netCfg.GetClientCVar(session.Channel, MentorCVars.ReviewSeen);
        var since = DateTime.UtcNow - ReviewNoticeWindow;
        var latest = (await _db.GetMentorApplicationsAsync(null, session.UserId.UserId))
            .FirstOrDefault(a => a.State is StateApproved or StateDenied && a.Id > seen && a.ReviewedAt > since);

        if (latest == null || session.Status == SessionStatus.Disconnected)
            return;

        TellReview(session.UserId, latest.Id, latest.State == StateApproved
            ? Loc.GetString("wg-mentor-app-approved")
            : Loc.GetString("wg-mentor-app-denied",
                ("reason", latest.Reason ?? ""),
                ("date", MentorRows.Utc(latest.ReapplyAfter ?? DateTime.UtcNow))));
    }

    /// <summary>Tells a connected player how their application went and has their client remember it; nothing when away.</summary>
    private void TellReview(NetUserId user, int id, string message)
    {
        if (!_players.TryGetSessionById(user, out var session) || session.Status == SessionStatus.Disconnected)
            return;

        _chat.DispatchServerMessage(session, message);
        RaiseNetworkEvent(new WGMentorReviewSeenEvent { Id = id }, session);
    }

    #endregion

    private void Notify(NetUserId user, string message)
    {
        if (_players.TryGetSessionById(user, out var session) && session.Status != SessionStatus.Disconnected)
            _chat.DispatchServerMessage(session, message);
    }

    /// <summary>Who a log names: the session when they're online, so the entry is attached to that player.</summary>
    private object Who(NetUserId? user, ICommonSession? session)
    {
        if (session != null)
            return session;

        return user is { } id && _players.TryGetSessionById(id, out var found) ? found : NameOf(user, null);
    }

    private string NameOf(NetUserId? user, ICommonSession? session)
    {
        if (session != null)
            return session.Name;

        if (user == null)
            return "the panel";

        return _players.TryGetSessionById(user.Value, out var found) ? found.Name : user.Value.ToString();
    }

    private async Task Guard(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            Log.Error($"Mentor application work failed: {e}");
        }
    }
}

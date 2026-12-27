using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._WG.Mentors;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Mentors;

/// <summary>
/// The server side of the staff Mentors tab and of the Seniors' applications list: the roster with its numbers,
/// one row's history at a time, pending applications, stored tickets and their transcripts, and the changes made from
/// there.
/// </summary>
public sealed partial class WGMentorStaffSystem : EntitySystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private WGMentorApplicationSystem _applications = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private WGMentorSystem _mentors = default!;
    [Dependency] private IPlayerManager _players = default!;

    /// <summary>Most tickets one search returns.</summary>
    private const int TicketLimit = 100;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorStaffRequestEvent>((ev, args) => _ = Guard(args.SenderSession, () => SendViewAsync(args.SenderSession, ev)));
        SubscribeNetworkEvent<WGMentorStaffActionEvent>((ev, args) => _ = Guard(args.SenderSession, () => ActAsync(args.SenderSession, ev)));
        SubscribeNetworkEvent<WGMentorReviewEvent>((ev, args) => _ = Guard(args.SenderSession, () => ReviewAsync(args.SenderSession, ev)));
        SubscribeNetworkEvent<WGMentorTranscriptRequestEvent>((ev, args) => _ = Guard(args.SenderSession, () => SendTranscriptAsync(args.SenderSession, ev.Id)));
    }

    /// <summary>Staff who see the Mentors tab: the Adminhelp or Moderator flag.</summary>
    public bool IsStaff(ICommonSession session)
    {
        return _admin.HasAdminFlag(session, AdminFlags.Adminhelp) || _admin.HasAdminFlag(session, AdminFlags.Moderator);
    }

    /// <summary>Whether a player may read waiting applications: all staff who see the Mentors tab, and reviewers.</summary>
    public bool CanSeeApplications(ICommonSession session)
    {
        return IsStaff(session) || _applications.CanReview(session);
    }

    private async Task SendApplicationsAsync(ICommonSession session)
    {
        Send(session, new WGMentorStaffApplicationsEvent
        {
            Rows = await ApplicationsAsync(session),
            CanDecide = _applications.CanReview(session),
        });
    }

    private async Task SendViewAsync(ICommonSession session, WGMentorStaffRequestEvent ev)
    {
        switch (ev.View)
        {
            case MentorStaffView.Roster when IsStaff(session):
                Send(session, new WGMentorStaffRosterEvent { Rows = await RosterAsync() });
                break;
            case MentorStaffView.Applications when CanSeeApplications(session):
                await SendApplicationsAsync(session);
                break;
            case MentorStaffView.Tickets when IsStaff(session):
                Send(session, new WGMentorStaffTicketsEvent { Rows = await TicketsAsync(ev.Search) });
                break;
            case MentorStaffView.History when IsStaff(session) && ev.User is { } user:
                Send(session, new WGMentorStaffHistoryEvent { User = user, Lines = await HistoryAsync(user) });
                break;
            default:
                Result(session, ev.View == MentorStaffView.Applications ? MentorStaffResultKind.Review : MentorStaffResultKind.Roster,
                    Loc.GetString("wg-mentor-tab-no-access"));
                break;
        }
    }

    /// <summary>Every roster row, active ones first, with their names and resolved-ticket numbers. History comes one row at a time.</summary>
    public async Task<List<MentorRosterRow>> RosterAsync()
    {
        var mentors = await _db.GetMentorsAsync();
        var credits = await _db.GetMentorCreditsAsync();
        var names = await NamesAsync(mentors.Select(m => m.UserId));

        var rows = new List<MentorRosterRow>();
        foreach (var row in mentors)
        {
            var user = new NetUserId(row.UserId);
            var (resolved, rated, helpful) = credits.GetValueOrDefault(row.UserId);
            rows.Add(new MentorRosterRow
            {
                User = user,
                Name = Name(names, row.UserId),
                Tier = MentorRows.TierFromDb(row.Tier),
                State = row.State,
                Connected = _players.TryGetSessionById(user, out _),
                OnDuty = _mentors.IsOnDuty(user),
                GrantedAt = row.GrantedAt,
                LastActiveAt = row.LastActiveAt,
                Resolved = resolved,
                Rated = rated,
                Helpful = helpful,
                Notes = row.StaffNotes,
            });
        }

        return rows
            .OrderBy(r => MentorRows.OnRoster(r.State) ? 0 : 1)
            .ThenByDescending(r => r.Tier)
            .ThenBy(r => r.Name)
            .ToList();
    }

    /// <summary>One roster row's history, oldest first, with who made each change by name.</summary>
    public async Task<List<MentorHistoryLine>> HistoryAsync(NetUserId user)
    {
        if (await _db.GetMentorAsync(user.UserId) is not { } row)
            return new List<MentorHistoryLine>();

        var history = MentorRows.History(row);
        var names = await NamesAsync(history.Where(e => e.By != null).Select(e => e.By!.Value));
        return history.Select(e => new MentorHistoryLine
            {
                At = e.At,
                By = e.By is { } by ? Name(names, by) : e.Via ?? "",
                What = e.What,
                Why = e.Why,
            })
            .ToList();
    }

    /// <summary>
    /// Pending applications, oldest first, with their answers. Staff with Moderator see what kept each one from
    /// going through at once, notes only with ViewNotes; a Senior Mentor or other staff see only that it needs a look.
    /// </summary>
    public Task<List<MentorApplicationRow>> ApplicationsAsync(ICommonSession viewer)
    {
        return ApplicationsAsync(_admin.HasAdminFlag(viewer, AdminFlags.Moderator), _admin.HasAdminFlag(viewer, AdminFlags.ViewNotes));
    }

    /// <inheritdoc cref="ApplicationsAsync(ICommonSession)"/>
    public async Task<List<MentorApplicationRow>> ApplicationsAsync(bool moderator, bool viewNotes)
    {
        var pending = (await _db.GetMentorApplicationsAsync(WGMentorApplicationSystem.StatePending, null))
            .OrderBy(a => a.Id)
            .ToList();
        var names = await NamesAsync(pending.Select(a => a.UserId));

        var rows = new List<MentorApplicationRow>();
        foreach (var application in pending)
        {
            Dictionary<string, string> answers;
            try
            {
                answers = JsonSerializer.Deserialize<Dictionary<string, string>>(application.Answers) ?? new();
            }
            catch (JsonException)
            {
                answers = new();
            }

            var concerns = WGMentorApplicationSystem.StoredConcerns(application);
            var notes = concerns.Where(c => c.Kind is MentorConcern.MinorNotes or MentorConcern.SecretNotes).ToList();
            var shown = !moderator ? new List<MentorConcernLine>()
                : viewNotes ? concerns
                : concerns.Except(notes).ToList();

            rows.Add(new MentorApplicationRow
            {
                Id = application.Id,
                User = new NetUserId(application.UserId),
                Name = Name(names, application.UserId),
                CreatedAt = application.CreatedAt,
                Hours = application.PlaytimeMinutes / 60,
                Answers = answers,
                Concerns = shown,
                NotesHidden = moderator && !viewNotes && notes.Count > 0,
                NeedsStaff = !moderator && concerns.Count > 0,
            });
        }

        return rows;
    }

    /// <summary>
    /// Stored tickets: one by number ("#12"), those of a player or mentor by name, or the latest. A bare number is
    /// tried as both a ticket number and a name.
    /// </summary>
    private async Task<List<MentorTicketRow>> TicketsAsync(string search)
    {
        search = search.Trim();
        var tickets = new List<WolfgateMentorTicket>();
        if (search.Length == 0)
        {
            tickets = await _db.GetMentorTicketsAsync(null, null, null, TicketLimit);
        }
        else
        {
            var numberOnly = search.StartsWith('#');
            if (int.TryParse(search.TrimStart('#'), out var id) && await _db.GetMentorTicketAsync(id) is { } one)
                tickets.Add(one);

            if (!numberOnly && await _locator.LookupIdByNameOrIdAsync(search) is { } located)
            {
                tickets.AddRange(await _db.GetMentorTicketsAsync(located.UserId.UserId, null, null, TicketLimit));
                tickets.AddRange(await _db.GetMentorTicketsAsync(null, located.UserId.UserId, null, TicketLimit));
            }

            tickets = tickets.DistinctBy(t => t.Id).OrderByDescending(t => t.Id).Take(TicketLimit).ToList();
        }

        var names = await NamesAsync(tickets.Select(t => t.PlayerUserId)
            .Concat(tickets.Where(t => t.ClaimedBy != null).Select(t => t.ClaimedBy!.Value)));

        return tickets.Select(ticket => new MentorTicketRow
            {
                Id = ticket.Id,
                OpenedAt = ticket.OpenedAt,
                Player = Name(names, ticket.PlayerUserId),
                Character = ticket.CharacterName,
                Mentor = ticket.ClaimedBy is { } mentor ? Name(names, mentor) : "",
                CloseReason = ticket.CloseReason ?? "",
                Rating = ticket.Rating,
            })
            .ToList();
    }

    private async Task SendTranscriptAsync(ICommonSession session, int id)
    {
        if (!IsStaff(session) || await _db.GetMentorTicketAsync(id) is not { } ticket)
            return;

        var names = await NamesAsync(ticket.Messages.Where(m => m.SenderUserId != null).Select(m => m.SenderUserId!.Value)
            .Append(ticket.PlayerUserId));
        var player = Name(names, ticket.PlayerUserId);
        var lines = new List<string>();
        foreach (var message in ticket.Messages)
        {
            var sender = message.SenderRole switch
            {
                "player" => $"{ticket.CharacterName} ({player})",
                "system" => "",
                _ => message.SenderUserId is { } user ? Name(names, user) : "",
            };

            var text = message.Text.Length == 0 ? Loc.GetString("wg-mentor-tab-transcript-cleared") : message.Text;
            lines.Add(sender.Length == 0 ? $"{message.SentAt:HH:mm} {text}" : $"{message.SentAt:HH:mm} {sender}: {text}");
        }

        Send(session, new WGMentorTranscriptEvent { Id = id, Lines = lines });
    }

    private async Task ActAsync(ICommonSession session, WGMentorStaffActionEvent ev)
    {
        if (!_admin.HasAdminFlag(session, AdminFlags.Moderator))
        {
            Result(session, MentorStaffResultKind.Roster, Loc.GetString("wg-mentor-tab-no-access"));
            return;
        }

        if (await _locator.LookupIdByNameOrIdAsync(ev.Player.Trim()) is not { } located)
        {
            Result(session, MentorStaffResultKind.Roster, Loc.GetString("wg-mentor-cmd-no-player", ("player", ev.Player)));
            return;
        }

        var user = located.UserId;
        var actor = session.UserId;

        // Grant in the tab only adds; on someone already on the roster it would quietly change their tier.
        if (ev.Action == MentorStaffAction.Grant && await _db.GetMentorAsync(user.UserId) is { } existing
            && MentorRows.OnRoster(existing))
        {
            Result(session, MentorStaffResultKind.Roster, Loc.GetString("wg-mentor-tab-grant-on-roster", ("player", located.Username)));
            return;
        }

        // The revoke reason; notes go in as typed.
        var text = ev.Text.Trim();
        if (text.Length > MentorReviewRules.MaxReasonLength)
            text = text[..MentorReviewRules.MaxReasonLength];

        var done = ev.Action switch
        {
            MentorStaffAction.Grant => await _mentors.GrantAsync(user, ev.Tier, actor, MentorRows.SourceStaff),
            MentorStaffAction.Revoke => text.Length > 0 && await _mentors.RevokeAsync(user, actor, text),
            MentorStaffAction.Tier => await _mentors.SetTierAsync(user, ev.Tier, actor),
            MentorStaffAction.Restore => await _mentors.RestoreAsync(user, actor) != null,
            MentorStaffAction.Notes => await _mentors.SetNotesAsync(user, ev.Text, actor),
            _ => false,
        };

        Result(session, MentorStaffResultKind.Roster, done
            ? Loc.GetString("wg-mentor-tab-done", ("action", ev.Action.ToString().ToLowerInvariant()), ("player", located.Username),
                ("tier", MentorRows.TierName(ev.Tier)))
            : await WhyNotAsync(user, ev.Action, text, located.Username));
        Send(session, new WGMentorStaffRosterEvent { Rows = await RosterAsync() });
    }

    /// <summary>Why a roster change from the tab changed nothing, read back from the row and the bans.</summary>
    private async Task<string> WhyNotAsync(NetUserId user, MentorStaffAction action, string text, string name)
    {
        if (action == MentorStaffAction.Revoke && text.Length == 0)
            return Loc.GetString("wg-mentor-tab-revoke-no-reason");

        if (action is MentorStaffAction.Grant or MentorStaffAction.Restore && (await _mentors.BanStateAsync(user)).Banned)
            return Loc.GetString("wg-mentor-cmd-banned", ("player", name));

        var row = await _db.GetMentorAsync(user.UserId);
        if (action != MentorStaffAction.Grant && (row == null || !MentorRows.OnRoster(row)))
            return Loc.GetString("wg-mentor-cmd-not-on-roster", ("player", name));

        if (action == MentorStaffAction.Grant && row != null && MentorRows.OnRoster(row) && row.State != MentorRows.StateActive)
            return Loc.GetString("wg-mentor-cmd-grant-restore", ("player", name));

        return action == MentorStaffAction.Restore
            ? Loc.GetString("wg-mentor-cmd-not-restorable", ("player", name))
            : Loc.GetString("wg-mentor-tab-not-done", ("player", name));
    }

    private async Task ReviewAsync(ICommonSession session, WGMentorReviewEvent ev)
    {
        if (!_applications.CanReview(session))
        {
            Result(session, MentorStaffResultKind.Review, Loc.GetString("wg-mentor-tab-no-access"));
            return;
        }

        var moderator = _admin.HasAdminFlag(session, AdminFlags.Moderator);
        var problem = await _applications.ReviewAsync(ev.Id, ev.Approve, ev.Reason, ev.ReapplyDays, session.UserId, moderator);
        Result(session, MentorStaffResultKind.Review,
            problem ?? Loc.GetString(ev.Approve ? "wg-mentor-review-approved" : "wg-mentor-review-denied"));
        await SendApplicationsAsync(session);
    }

    /// <summary>Usernames for many players in one query.</summary>
    private Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> users)
    {
        return _db.GetPlayerNamesAsync(users.Distinct().ToList());
    }

    /// <summary>A player's name from a lookup, or their user id when they have no record.</summary>
    private static string Name(Dictionary<Guid, string> names, Guid user)
    {
        return names.GetValueOrDefault(user) ?? user.ToString();
    }

    private void Result(ICommonSession session, MentorStaffResultKind kind, string message)
    {
        Send(session, new WGMentorStaffResultEvent { Kind = kind, Message = message });
    }

    private void Send(ICommonSession session, EntityEventArgs ev)
    {
        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(ev, session);
    }

    private async Task Guard(ICommonSession session, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            Log.Error($"Mentors tab request from {session.Name} failed: {e}");
            Result(session, MentorStaffResultKind.Roster, Loc.GetString("wg-mentor-cmd-failed"));
        }
    }
}

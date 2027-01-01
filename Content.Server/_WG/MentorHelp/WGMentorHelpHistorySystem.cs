using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Server._WG.Mentors;
using Content.Server.Database;
using Content.Shared._WG.MentorHelp;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.MentorHelp;

/// <summary>A page of History results.</summary>
public sealed record MentorHelpHistoryPage(List<MentorHelpHistoryRow> Rows, bool More);

/// <summary>
/// The History tab of the Mentor Help window: stored tickets newest first, searched in the database by number, name or
/// message text, and one ticket's conversation at a time. Staff see every ticket. A Mentor sees the ones they claimed,
/// wrote in or visited, and their own questions, named as the queue names them.
/// </summary>
public sealed partial class WGMentorHelpHistorySystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGMentorHelpSystem _help = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGMentorSystem _mentors = default!;

    /// <summary>What a username can look like; anything else isn't looked up as one.</summary>
    private static readonly Regex UsernamePattern = new("^[A-Za-z0-9_]{3,32}$", RegexOptions.Compiled);

    /// <summary>Players with a search, or a conversation, being fetched; another of the same from them is dropped until it is done.</summary>
    private readonly HashSet<NetUserId> _searching = new();
    private readonly HashSet<NetUserId> _reading = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorHelpHistoryRequest>(OnSearchRequest);
        SubscribeNetworkEvent<WGMentorHelpHistoryTranscriptRequest>(OnTranscriptRequest);
    }

    /// <summary>Who may use the History tab: Mentors on the roster, on duty or not, and staff.</summary>
    public bool MayUse(ICommonSession session)
    {
        return _help.IsStaff(session) || _mentors.IsMentor(session.UserId);
    }

    private void OnSearchRequest(WGMentorHelpHistoryRequest ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var search = ev.Search.Length > MentorHelpHistoryLimits.MaxSearchLength
            ? ev.Search[..MentorHelpHistoryLimits.MaxSearchLength]
            : ev.Search;
        var before = Math.Max(0, ev.Before);

        Start(session, _searching, async () =>
        {
            var page = await SearchAsync(session, search, before);
            Send(session, new WGMentorHelpHistoryEvent { Search = search, Before = before, Rows = page.Rows, More = page.More });
        });
    }

    private void OnTranscriptRequest(WGMentorHelpHistoryTranscriptRequest ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        Start(session, _reading, async () =>
        {
            if (await TranscriptAsync(session, ev.Id) is { } lines)
                Send(session, new WGMentorHelpHistoryTranscriptEvent { Id = ev.Id, Lines = lines });
        });
    }

    /// <summary>
    /// Runs a request from a player who may use the tab, within the Mentor Help rate limit and one at a time, so a
    /// held-down search key can't queue scans.
    /// </summary>
    private void Start(ICommonSession session, HashSet<NetUserId> busy, Func<Task> work)
    {
        if (!MayUse(session) || !_help.CountRequest(session) || !busy.Add(session.UserId))
            return;

        _ = Run(session, busy, work);
    }

    private async Task Run(ICommonSession session, HashSet<NetUserId> busy, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception e)
        {
            Log.Error($"Mentor Help history request from {session.Name} failed: {e}");
        }
        finally
        {
            busy.Remove(session.UserId);
        }
    }

    /// <summary>
    /// One page of the tickets a reader may see that match a search, newest first. A search is a ticket number
    /// ("#12" for the number alone), part of an asker's character name, a responder's username (staff: anyone's), or,
    /// from <see cref="MentorHelpHistoryLimits.MinTextSearch"/> letters, words from the messages.
    /// </summary>
    public async Task<MentorHelpHistoryPage> SearchAsync(ICommonSession viewer, string search, int before)
    {
        var staff = _help.IsStaff(viewer);
        var query = new MentorTicketSearch
        {
            Viewer = staff ? null : viewer.UserId.UserId,
            Secrets = _help.MaySeeSecrets(viewer),
            Before = before,
            // One more than a page, to know whether another follows.
            Limit = MentorHelpHistoryLimits.PageSize + 1,
        };

        search = search.Trim();
        if (search.Length > 0)
        {
            var numberOnly = search.StartsWith('#');
            if (int.TryParse(search.TrimStart('#'), out var number))
                query.Number = number;

            if (!numberOnly)
            {
                var lower = search.ToLowerInvariant();
                query.Name = lower;
                if (search.Length >= MentorHelpHistoryLimits.MinTextSearch)
                    query.Text = lower;

                if (UsernamePattern.IsMatch(search))
                    query.User = await FindUserAsync(search);
            }

            // "#" and nothing usable after it finds nothing, rather than everything.
            if (query.Number == null && query.Name == null)
                return new MentorHelpHistoryPage(new List<MentorHelpHistoryRow>(), false);
        }

        var tickets = await _db.SearchMentorTicketsAsync(query);
        var more = tickets.Count > MentorHelpHistoryLimits.PageSize;
        if (more)
            tickets.RemoveAt(tickets.Count - 1);

        var names = await _db.GetPlayerNamesAsync(tickets.Select(t => t.PlayerUserId)
            .Concat(tickets.Where(t => t.ClaimedBy != null).Select(t => t.ClaimedBy!.Value))
            .Distinct()
            .ToList());

        var rows = tickets.Select(ticket =>
            {
                var mine = ticket.PlayerUserId == viewer.UserId.UserId;
                return new MentorHelpHistoryRow
                {
                    Id = ticket.Id,
                    OpenedAt = ticket.OpenedAt,
                    Asker = AskerName(ticket, staff, mine),
                    AskerUsername = staff ? names.GetValueOrDefault(ticket.PlayerUserId) : null,
                    Mentor = ticket.ClaimedBy is { } held ? ResponderName(names, held, mine) : null,
                    Closed = ticket.ClosedAt != null,
                    CloseReason = ticket.ClosedAt != null ? ReasonFromDb(ticket.CloseReason) : null,
                    Rating = ticket.Rating,
                    Topic = ticket.Topic,
                    Secret = ticket.SecretRole,
                    Mine = mine,
                };
            })
            .ToList();

        return new MentorHelpHistoryPage(rows, more);
    }

    /// <summary>
    /// A player by username, connected or in our database. The player locator also asks the login server for names it
    /// doesn't know, which would make every word search wait on it.
    /// </summary>
    private async Task<Guid?> FindUserAsync(string name)
    {
        if (_players.TryGetSessionByUsername(name, out var session))
            return session.UserId.UserId;

        return (await _db.GetPlayerRecordByUserName(name))?.UserId.UserId;
    }

    /// <summary>
    /// A stored ticket's conversation as the reader may see it, named as in the live conversation; null when it isn't
    /// theirs to read. Visit rows are left out, as live; notes for responders are left out of the reader's own question.
    /// </summary>
    public async Task<List<MentorHelpLine>?> TranscriptAsync(ICommonSession viewer, int id)
    {
        if (await _db.GetMentorTicketAsync(id) is not { } ticket)
            return null;

        var me = viewer.UserId.UserId;
        var staff = _help.IsStaff(viewer);
        var mine = ticket.PlayerUserId == me;
        if (!staff && !mine && ticket.ClaimedBy != me && ticket.Messages.All(m => m.SenderUserId != me))
            return null;

        if (!mine && ticket.SecretRole && !_help.MaySeeSecrets(viewer))
            return null;

        var names = await _db.GetPlayerNamesAsync(ticket.Messages
            .Where(m => m.SenderUserId != null)
            .Select(m => m.SenderUserId!.Value)
            .Distinct()
            .ToList());

        var asker = AskerName(ticket, staff, mine);
        var lines = new List<MentorHelpLine>();
        foreach (var message in ticket.Messages)
        {
            MentorSenderRole role;
            switch (message.SenderRole)
            {
                case "player":
                    role = MentorSenderRole.Player;
                    break;
                case "mentor":
                case "note":
                    role = MentorSenderRole.Mentor;
                    break;
                case "staff":
                    role = MentorSenderRole.Staff;
                    break;
                case "system":
                    role = MentorSenderRole.System;
                    break;
                default:
                    continue;
            }

            if (mine && message.SenderRole == "note")
                continue;

            lines.Add(new MentorHelpLine
            {
                // The asker isn't told which of their answers came from staff.
                Role = mine && role == MentorSenderRole.Staff ? MentorSenderRole.Mentor : role,
                Sender = role switch
                {
                    MentorSenderRole.System => string.Empty,
                    MentorSenderRole.Player when mine => Loc.GetString("wg-mhelp-sender-you"),
                    MentorSenderRole.Player => asker,
                    _ when message.SenderUserId is { } sender => ResponderName(names, sender, mine),
                    _ => Loc.GetString("wg-mhelp-sender-mentor"),
                },
                Text = message.Text.Length > 0 ? message.Text : Loc.GetString("wg-mhelp-history-cleared"),
                SentAt = message.SentAt,
                Own = message.SenderUserId == me,
            });
        }

        return lines;
    }

    /// <summary>The asker as the reader may name them: someone else's spoiler-safe question hides who asked it from a Mentor.</summary>
    private string AskerName(WolfgateMentorTicket ticket, bool staff, bool mine)
    {
        return ticket.SecretRole && !staff && !mine ? Loc.GetString("wg-mhelp-asker-secret") : ticket.CharacterName;
    }

    /// <summary>A responder by username; only "Mentor" on the reader's own question, as the asker sees them.</summary>
    private string ResponderName(Dictionary<Guid, string> names, Guid user, bool mine)
    {
        return !mine && names.GetValueOrDefault(user) is { } name ? name : Loc.GetString("wg-mhelp-sender-mentor");
    }

    private static MentorCloseReason? ReasonFromDb(string? reason)
    {
        foreach (var known in Enum.GetValues<MentorCloseReason>())
        {
            if (WGMentorHelpSystem.ReasonToDb(known) == reason)
                return known;
        }

        return null;
    }

    private void Send(ICommonSession session, EntityEventArgs ev)
    {
        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(ev, session);
    }
}

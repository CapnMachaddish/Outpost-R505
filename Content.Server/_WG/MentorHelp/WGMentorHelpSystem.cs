using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Mentors;
using Content.Server._WG.Newbie;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Players.RateLimiting;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.EventStaff;
using Content.Shared._WG.MentorCritters;
using Content.Shared._WG.MentorHelp;
using Content.Shared._WG.Mentors;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players.RateLimiting;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.MentorHelp;

/// <summary>What became of a request to open a ticket.</summary>
public enum MentorHelpOpenResult : byte
{
    Opened,
    Disabled,
    Muted,
    Empty,
    TooLong,
    Cooldown,
    AlreadyOpen,
}

/// <summary>
/// Mentor Help tickets: opened by players, answered by on-duty mentors and staff, closed by resolve, the player, idling,
/// the staff fallback or the round's end. Tickets live in memory for the round, closed ones too (the latest
/// <see cref="MaxKeptClosed"/>), so a reconnect or a regained Mentor status brings them back; every message and state
/// change is written to the database in the background. Names follow D6: the asker sees responders only as "Mentor 1",
/// "Mentor 2" (or "Staff 2", for Staff who chose it), responders see the asker only by character name, staff see both.
/// </summary>
public sealed partial class WGMentorHelpSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private BwoinkSystem _bwoink = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGMentorHelpDiscordSystem _discord = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetConfigurationManager _netCfg = default!;
    [Dependency] private PlayerRateLimitManager _rateLimit = default!;
    [Dependency] private ServerDbEntryManager _serverEntry = default!;
    [Dependency] private WGMentorSystem _mentors = default!;
    [Dependency] private WGNewbieTagSystem _newbie = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Longest message a player or mentor may send.</summary>
    public const int MaxLength = MentorHelpLimits.MaxLength;

    /// <summary>Longest rating comment.</summary>
    public const int MaxCommentLength = 200;

    /// <summary>How long a closed ticket may be reopened, rated and is still shown.</summary>
    public static readonly TimeSpan ReopenWindow = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>How many quick retries a ticket's row gets before retrying once a minute.</summary>
    private const int InsertAttempts = 5;

    /// <summary>After this many tries a ticket's row is given up on, and the writes queued behind it with it.</summary>
    private const int InsertGiveUp = 20;

    /// <summary>The longest character name the ticket row holds.</summary>
    private const int CharacterNameLength = 64;

    /// <summary>Lines a ticket takes; past this the conversation belongs with staff or in a new question.</summary>
    public const int MaxLines = 200;

    /// <summary>Closed tickets kept for the round; past this the oldest closed one is forgotten.</summary>
    public const int MaxKeptClosed = 100;

    /// <summary>How many of an asker's earlier questions this round they are sent.</summary>
    public const int MaxHistory = 20;

    /// <summary>Rate limit on everything a client asks Mentor Help to do.</summary>
    private const string RateLimitKey = "MentorHelp";

    /// <summary>Rate limit on typing marks and refreshes, which come more often.</summary>
    private const string QuietRateLimitKey = "MentorHelpQuiet";

    private static readonly TimeSpan InsertRetryDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan InsertSlowRetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>How long a typing mark lasts without a fresh one.</summary>
    private static readonly TimeSpan TypingTimeout = TimeSpan.FromSeconds(10);

    private readonly Dictionary<int, MentorTicket> _tickets = new();
    private readonly Dictionary<NetUserId, TimeSpan> _lastOpened = new();
    private int _nextId = 1;
    private TimeSpan _nextCheck;

    /// <summary>Responders' queues are due to be sent again at the next tick.</summary>
    private bool _refreshResponders;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<WGMentorHelpOpenRequest>(OnOpenRequest);
        SubscribeNetworkEvent<WGMentorHelpPostRequest>(OnPostRequest);
        SubscribeNetworkEvent<WGMentorHelpActionRequest>(OnActionRequest);
        SubscribeNetworkEvent<WGMentorHelpPlayerActionRequest>(OnPlayerActionRequest);
        SubscribeNetworkEvent<WGMentorHelpRefreshRequest>(OnRefreshRequest);
        SubscribeNetworkEvent<WGMentorHelpFromAHelpRequest>(OnFromAHelpRequest);
        SubscribeNetworkEvent<WGMentorHelpTypingRequest>(OnTypingRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PlayerAttachedEvent>(args => OnAttachChanged(args.Player));
        SubscribeLocalEvent<PlayerDetachedEvent>(args => OnAttachChanged(args.Player));

        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        _admin.OnPermsChanged += OnPermsChanged;
        _mentors.StatusChanged += OnMentorStatusChanged;

        _rateLimit.Register(RateLimitKey, new RateLimitRegistration(MentorHelpCVars.RateLimitPeriod,
            MentorHelpCVars.RateLimitCount,
            session => Notice(session.UserId, Loc.GetString("wg-mhelp-rate-limited"))));
        _rateLimit.Register(QuietRateLimitKey, new RateLimitRegistration(MentorHelpCVars.QuietRateLimitPeriod,
            MentorHelpCVars.QuietRateLimitCount,
            null));
    }

    /// <summary>Raised when a client asks for its state again and may have it: the canned answers go with it.</summary>
    public event Action<ICommonSession>? StateRequested;

    /// <summary>
    /// Counts a request from a client against its Mentor Help rate limit; false when it is over and must be dropped.
    /// Staff aren't limited, as in the ahelp.
    /// </summary>
    public bool CountRequest(ICommonSession session, bool quiet = false)
    {
        if (session.Status == SessionStatus.Disconnected)
            return false;

        if (IsStaff(session))
            return true;

        return _rateLimit.CountAction(session, quiet ? QuietRateLimitKey : RateLimitKey) == RateLimitStatus.Allowed;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        _admin.OnPermsChanged -= OnPermsChanged;
        _mentors.StatusChanged -= OnMentorStatusChanged;
    }

    /// <summary>Raised after a ticket closes, for whatever followed it (a mentor watching, a critter).</summary>
    public event Action<MentorTicket>? TicketClosed;

    /// <summary>Every ticket held this round, open and closed.</summary>
    public IReadOnlyDictionary<int, MentorTicket> Tickets => _tickets;

    /// <summary>Whether a connected player has a Mentor Help mute (the <c>Mentor:Help</c> role ban) in force.</summary>
    public bool IsMuted(NetUserId player)
    {
        return _bans.HasRoleBanInForce(player, MentorBans.HelpRole);
    }

    /// <summary>A player's open ticket, or null.</summary>
    public MentorTicket? GetOpenTicket(NetUserId player)
    {
        return _tickets.Values.FirstOrDefault(t => t.Player == player && !t.Closed);
    }

    /// <summary>A player's latest ticket this round, open or closed, or null.</summary>
    public MentorTicket? GetLatestTicket(NetUserId player)
    {
        return _tickets.Values.Where(t => t.Player == player).MaxBy(t => t.Id);
    }

    /// <summary>
    /// The ticket the asker's window shows: their latest, unless it closed longer than the reopen window ago and is
    /// only among their earlier questions now.
    /// </summary>
    public MentorTicket? GetCurrentTicket(NetUserId player)
    {
        return GetLatestTicket(player) is { Archived: false } ticket ? ticket : null;
    }

    /// <summary>Staff who see every ticket: the Adminhelp or Event flag.</summary>
    public bool IsStaff(ICommonSession session)
    {
        return _admin.GetAdminData(session) is { Active: true } data
               && (data.HasFlag(AdminFlags.Adminhelp) || data.HasFlag(AdminFlags.Event));
    }

    /// <summary>Whether a player answers tickets: a mentor on duty, or staff.</summary>
    public bool IsResponder(ICommonSession session)
    {
        return IsStaff(session) || _mentors.IsOnDuty(session.UserId);
    }

    /// <summary>
    /// Whether a responder may see a ticket. A spoiler-safe one only reaches mentors who are out of the round, and
    /// staff. Nobody answers their own question.
    /// </summary>
    public bool CanSee(ICommonSession session, MentorTicket ticket)
    {
        if (session.UserId == ticket.Player || !IsResponder(session))
            return false;

        return !ticket.Secret || IsStaff(session) || !InRound(session) && !HasLiveBody(session);
    }

    /// <summary>
    /// Whether a ticket is in a responder's queue: one they may see, and once it is archived, only for staff and the
    /// responders who held or wrote in it.
    /// </summary>
    public bool Listed(ICommonSession session, MentorTicket ticket)
    {
        if (!CanSee(session, ticket))
            return false;

        return !ticket.Archived || ticket.Claimer == session.UserId || ticket.Participants.Contains(session.UserId)
               || IsStaff(session);
    }

    /// <summary>
    /// Whether a player's character this round is alive somewhere, even while they look on as a ghost: they may go
    /// back to it, so they count as playing for spoiler-safe tickets. A critter a ghost went into for good isn't one.
    /// </summary>
    private bool HasLiveBody(ICommonSession session)
    {
        return _mind.TryGetMind(session, out _, out var mind)
               && mind.OwnedEntity is { } body
               && !HasComp<GhostComponent>(body)
               && !(TryComp<WGMentorCritterComponent>(body, out var critter) && critter.FromGhost)
               && !_mobState.IsDead(body);
    }

    /// <summary>
    /// Whether a ticket goes in a player's queue: those listed for them to answer (see <see cref="Listed"/>), and a
    /// responder's own question.
    /// </summary>
    public bool CanList(ICommonSession session, MentorTicket ticket)
    {
        return Listed(session, ticket) || session.UserId == ticket.Player && IsResponder(session);
    }

    /// <summary>How the admin log names whoever acted in Mentor Help: their role, then the player.</summary>
    private string Role(ICommonSession session)
    {
        if (IsStaff(session))
            return "Staff";

        return _mentors.GetTier(session.UserId) switch
        {
            MentorTier.Trainee => "Trainee Mentor",
            MentorTier.Mentor => "Mentor",
            MentorTier.Senior => "Senior Mentor",
            _ => "Player",
        };
    }

    /// <summary>
    /// Whether a player has a living character in the round (not in the lobby, not a ghost or observer). A Mentor
    /// visiting as a critter counts as they were before it: a ghost who came stays out of the round.
    /// </summary>
    public bool InRound(ICommonSession session)
    {
        return session.AttachedEntity is { } entity && !HasComp<GhostComponent>(entity)
               && !(TryComp<WGMentorCritterComponent>(entity, out var critter) && critter.FromGhost);
    }

    #region Asker

    /// <summary>Opens a ticket for a player.</summary>
    public MentorHelpOpenResult Open(ICommonSession player, string text, string? topic, bool secret, bool fromAhelp = false)
    {
        if (!_cfg.GetCVar(MentorCVars.Enabled))
            return MentorHelpOpenResult.Disabled;

        if (IsMuted(player.UserId))
            return MentorHelpOpenResult.Muted;

        if (!Clean(text, MaxLength, out var clean, out var refusal))
            return refusal;

        if (GetOpenTicket(player.UserId) != null)
            return MentorHelpOpenResult.AlreadyOpen;

        var now = _timing.RealTime;
        var cooldown = TimeSpan.FromSeconds(_cfg.GetCVar(MentorHelpCVars.TicketCooldown));
        if (!fromAhelp && _lastOpened.TryGetValue(player.UserId, out var last) && now - last < cooldown)
            return MentorHelpOpenResult.Cooldown;

        _lastOpened[player.UserId] = now;

        var ticket = new MentorTicket
        {
            Id = _nextId++,
            Player = player.UserId,
            PlayerName = player.Name,
            CharacterName = CharacterName(player),
            Topic = topic != null && MentorHelpTopics.All.Contains(topic) ? topic : null,
            Secret = secret,
            Newbie = _newbie.IsTagged(player),
            FromAhelp = fromAhelp,
            OpenedAt = DateTime.UtcNow,
            OpenedTime = now,
            FallbackFrom = now,
            LastMessageTime = now,
        };

        _tickets[ticket.Id] = ticket;
        Insert(ticket);
        _discord.Opened(ticket);
        AddLine(ticket, MentorSenderRole.Player, player, clean);

        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(player)} {player:player} opened ticket #{ticket.Id}{(secret ? " (secret role)" : "")}{(fromAhelp ? " (from the ahelp)" : "")}: {clean}");

        // The question before this one moves to the asker's earlier questions.
        Publish(ticket, alert: true, everyone: true, history: true);
        return MentorHelpOpenResult.Opened;
    }

    /// <summary>
    /// The asker adds to their open ticket, or replies to one closed within the reopen window, which reopens it.
    /// False when they have neither or the text is refused.
    /// </summary>
    public bool PostAsPlayer(ICommonSession player, string text)
    {
        var ticket = GetOpenTicket(player.UserId);
        var reopening = false;
        if (ticket == null && GetLatestTicket(player.UserId) is { Closed: true } closed && CanReopen(closed) && MayAsk(player))
        {
            ticket = closed;
            reopening = true;
        }

        if (ticket == null || ticket.Lines.Count >= MaxLines || !Clean(text, MaxLength, out var clean, out _))
            return false;

        if (reopening)
        {
            DoReopen(ticket);
            _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low, $"Mentor Help: asker {player:player} reopened ticket #{ticket.Id} by replying");
        }

        ticket.AwaitingSince ??= _timing.RealTime;
        AddLine(ticket, MentorSenderRole.Player, player, clean);
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low, $"Mentor Help: asker {player:player} in ticket #{ticket.Id}: {clean}");
        Publish(ticket, alert: true, everyone: reopening && ticket.Claimer == null);
        return true;
    }

    /// <summary>The asker ends their open ticket.</summary>
    public bool End(ICommonSession player)
    {
        if (GetOpenTicket(player.UserId) is not { } ticket)
            return false;

        Close(ticket, MentorCloseReason.Player, player);
        return true;
    }

    /// <summary>The asker reopens their ticket within the reopen window, after a resolve, their own end or idling.</summary>
    public bool Reopen(ICommonSession player)
    {
        if (GetOpenTicket(player.UserId) != null
            || GetCurrentTicket(player.UserId) is not { Closed: true } ticket
            || !CanReopen(ticket)
            || !MayAsk(player))
        {
            return false;
        }

        DoReopen(ticket);
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low, $"Mentor Help: asker {player:player} reopened ticket #{ticket.Id}");
        Publish(ticket, alert: true, everyone: ticket.Claimer == null);
        return true;
    }

    /// <summary>
    /// A responder reopens a closed ticket within the reopen window: the claimer after a resolve, the asker's end or
    /// idling; staff after any close but the round's end. The ticket stays with whoever held it. False when the asker
    /// has another question open.
    /// </summary>
    public bool ReopenAsResponder(ICommonSession responder, int id)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || !ticket.Closed || !CanSee(responder, ticket)
            || GetOpenTicket(ticket.Player) != null || _timing.RealTime - ticket.ClosedTime >= ReopenWindow)
        {
            return false;
        }

        var staff = IsStaff(responder);
        if (!staff && !ClaimerMayReopen(ticket, responder))
            return false;

        if (ticket.CloseReason == MentorCloseReason.RoundEnd)
            return false;

        if (!staff)
            ticket.ReopenedByClaimer = true;

        DoReopen(ticket);
        Notice(ticket.Player, Loc.GetString("wg-mhelp-reopened-by-mentor"));
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(responder)} {responder:player} reopened ticket #{ticket.Id} of {ticket.PlayerName}");
        Publish(ticket, alert: true, everyone: ticket.Claimer == null);
        return true;
    }

    /// <summary>Whether a player may open or reopen a question: Mentor Help is on and they aren't locked out of it.</summary>
    private bool MayAsk(ICommonSession player)
    {
        return _cfg.GetCVar(MentorCVars.Enabled) && !IsMuted(player.UserId);
    }

    /// <summary>
    /// A claimer who isn't staff reopens only a question they marked answered, once: not one the asker ended or that
    /// idled out, so a reopen can't pester the asker or turn an idle close into a credited one.
    /// </summary>
    private bool ClaimerMayReopen(MentorTicket ticket, ICommonSession responder)
    {
        return ticket.Claimer == responder.UserId && ticket.CloseReason == MentorCloseReason.Resolved
               && !ticket.ReopenedByClaimer && CanReopen(ticket);
    }

    private void DoReopen(MentorTicket ticket)
    {
        // A rating given before stays until the asker rates again.
        if (ticket.Rating != null)
            ticket.MayRateAgain = true;

        ticket.Closed = false;
        ticket.CloseReason = null;
        ticket.ClosedAt = null;
        ticket.LastMessageTime = _timing.RealTime;
        // An unanswered ticket gets a full claim window again before it falls back to staff.
        ticket.FallbackFrom = _timing.RealTime;

        // A claimer who went off duty or left while it was closed can't answer it, so it goes back to the queue.
        if (ticket.Claimer is { } claimer
            && (!_players.TryGetSessionById(claimer, out var holder) || holder.Status == SessionStatus.Disconnected || !CanSee(holder, ticket)))
        {
            ticket.Claimer = null;
            ticket.ClaimerName = null;
        }

        // Reopened wanting more: whoever holds it has the claim window to answer.
        ticket.AwaitingSince = ticket.Claimer != null ? _timing.RealTime : null;
        Update(ticket);
    }

    /// <summary>The asker rates their closed, answered ticket once.</summary>
    public bool Rate(ICommonSession player, bool up, string? comment)
    {
        // Once a ticket, and once again after each reopen, replacing the rating before.
        if (GetCurrentTicket(player.UserId) is not { Closed: true, Answered: true } ticket
            || ticket.Rating != null && !ticket.MayRateAgain)
        {
            return false;
        }

        ticket.MayRateAgain = false;
        ticket.Rating = up ? 1 : -1;
        ticket.RatingComment = comment != null && Clean(comment, MaxCommentLength, out var clean, out _) ? clean : null;

        Update(ticket);
        if (ticket.Claimer is { } claimer)
            _ = PromoteAfterWrites(ticket, claimer);

        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: asker {player:player} rated ticket #{ticket.Id} {(up ? "up" : "down")}{(ticket.RatingComment != null ? $": {ticket.RatingComment}" : "")}");
        Publish(ticket);
        return true;
    }

    #endregion

    #region Responders

    /// <summary>A responder posts in a ticket. Claims it when nobody has.</summary>
    public bool PostAsResponder(ICommonSession responder, int id, string text)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || !CanSee(responder, ticket))
            return false;

        if (ticket.Lines.Count >= MaxLines || !Clean(text, MaxLength, out var clean, out _))
            return false;

        ticket.Claimer ??= responder.UserId;
        ticket.ClaimerName ??= responder.Name;
        ticket.Answered = true;
        ticket.AwaitingSince = null;
        ticket.FirstAnswerAt ??= DateTime.UtcNow;

        AddLine(ticket, IsStaff(responder) ? MentorSenderRole.Staff : MentorSenderRole.Mentor, responder, clean);
        Update(ticket);

        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(responder)} {responder:player} replied in ticket #{ticket.Id} of {ticket.PlayerName}: {clean}");
        Publish(ticket, alert: true);
        return true;
    }

    /// <summary>A responder takes an unclaimed ticket.</summary>
    public bool Claim(ICommonSession responder, int id)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || ticket.Claimer != null || !CanSee(responder, ticket))
            return false;

        SetClaimer(ticket, responder.UserId, responder.Name);
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(responder)} {responder:player} claimed ticket #{ticket.Id} of {ticket.PlayerName}");
        Publish(ticket);
        return true;
    }

    /// <summary>The claimer, or staff, lets a ticket go back to the queue.</summary>
    public bool Unclaim(ICommonSession responder, int id)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || ticket.Claimer == null || !CanSee(responder, ticket))
            return false;

        if (ticket.Claimer != responder.UserId && !IsStaff(responder))
            return false;

        var from = ticket.ClaimerName;
        SetClaimer(ticket, null, null);
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(responder)} {responder:player} unclaimed ticket #{ticket.Id} of {ticket.PlayerName}{(from != responder.Name ? $" from {from}" : "")}");
        Publish(ticket);
        return true;
    }

    /// <summary>A responder takes over a ticket another holds, with a note other responders see.</summary>
    public bool TakeOver(ICommonSession responder, int id, string? note)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || ticket.Claimer == null
            || ticket.Claimer == responder.UserId || !CanSee(responder, ticket))
        {
            return false;
        }

        var from = ticket.ClaimerName;
        SetClaimer(ticket, responder.UserId, responder.Name);
        string? accepted = null;
        if (note != null && Clean(note, MaxLength, out var clean, out _))
        {
            accepted = clean;
            AddLine(ticket, IsStaff(responder) ? MentorSenderRole.Staff : MentorSenderRole.Mentor, responder, clean, respondersOnly: true);
        }

        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(responder)} {responder:player} took over ticket #{ticket.Id} of {ticket.PlayerName} from {from}{(accepted != null ? $": {accepted}" : "")}");
        Publish(ticket);
        return true;
    }

    /// <summary>The claimer, or staff, hands a ticket to another responder who may see it.</summary>
    public bool Transfer(ICommonSession responder, int id, string target)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || !CanSee(responder, ticket))
            return false;

        if (ticket.Claimer != null && ticket.Claimer != responder.UserId && !IsStaff(responder))
            return false;

        if (!_players.TryGetSessionByUsername(target, out var to) || to == responder || to.UserId == ticket.Claimer
            || !CanSee(to, ticket) || !IsStaff(responder) && _admin.GetAdminData(to) is { Stealth: true })
        {
            return false;
        }

        SetClaimer(ticket, to.UserId, to.Name);
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: {Role(responder)} {responder:player} handed ticket #{ticket.Id} of {ticket.PlayerName} to {Role(to)} {to:target}");
        Publish(ticket, alert: true);
        return true;
    }

    /// <summary>
    /// Marks a ticket answered. The claimer or staff may; on an unclaimed ticket any responder may, and is credited.
    /// Only staff may close one nobody has answered: a resolve counts towards promotion.
    /// </summary>
    public bool Resolve(ICommonSession responder, int id)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || !CanSee(responder, ticket))
            return false;

        if (!ticket.Answered && !IsStaff(responder))
            return false;

        if (ticket.Claimer != null && ticket.Claimer != responder.UserId && !IsStaff(responder))
            return false;

        if (ticket.Claimer == null)
            SetClaimer(ticket, responder.UserId, responder.Name);

        Close(ticket, MentorCloseReason.Resolved, responder);
        return true;
    }

    /// <summary>
    /// Sends a ticket to staff as a Gameplay ahelp whose first line names the ticket, with the conversation under it,
    /// and closes it. The claimer or staff may; on an unclaimed ticket any responder may.
    /// </summary>
    public bool Escalate(ICommonSession responder, int id)
    {
        if (!_tickets.TryGetValue(id, out var ticket) || ticket.Closed || !CanSee(responder, ticket))
            return false;

        if (ticket.Claimer != null && ticket.Claimer != responder.UserId && !IsStaff(responder))
            return false;

        var header = Loc.GetString("wg-mhelp-ahelp-escalated", ("ticket", ticket.Id), ("mentor", responder.Name));
        _bwoink.RelayMentorTicket(ticket.Player, AHelpCategory.Gameplay, Tag(ticket), $"{header}\n{Transcript(ticket)}",
            Loc.GetString("wg-mhelp-ahelp-escalated-player"));
        Close(ticket, MentorCloseReason.Escalated, responder);
        OpenAHelp(ticket.Player, responder);
        return true;
    }

    /// <summary>The asker reports their latest ticket to staff as a Player-issue ahelp with the conversation. Once a ticket.</summary>
    public bool Report(ICommonSession player)
    {
        if (GetCurrentTicket(player.UserId) is not { Answered: true, Reported: false } ticket)
            return false;

        ticket.Reported = true;
        var header = Loc.GetString("wg-mhelp-ahelp-reported", ("ticket", ticket.Id));
        _bwoink.RelayMentorTicket(ticket.Player, AHelpCategory.Player, Tag(ticket), $"{header}\n{Transcript(ticket)}",
            Loc.GetString("wg-mhelp-ahelp-reported-player"));
        Notice(player.UserId, Loc.GetString("wg-mhelp-report-sent"));
        Publish(ticket);
        OpenAHelp(ticket.Player, null);

        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Medium,
            $"Mentor Help: asker {player:player} reported ticket #{ticket.Id} (answered by {ticket.ClaimerName ?? "nobody"}) to staff");
        return true;
    }

    /// <summary>
    /// Staff move a player's ahelp to Mentor Help: a ticket opens with the player's last ahelp message, both sides are
    /// told, and the ahelp is resolved. False when the player isn't connected or wrote nothing.
    /// </summary>
    public bool OpenFromAHelp(ICommonSession staff, NetUserId player)
    {
        // Only staff who may answer this ahelp: event staff can't move a player issue they can't read.
        if (!IsStaff(staff) || !_bwoink.WGCanAnswer(staff, player))
            return false;

        if (!_players.TryGetSessionById(player, out var session) || session.Status == SessionStatus.Disconnected)
        {
            StaffRefusal(player, "wg-mhelp-ahelp-send-offline");
            return false;
        }

        if (_bwoink.LastPlayerAHelpText(player) is not { Length: > 0 } text)
        {
            StaffRefusal(player, "wg-mhelp-ahelp-send-nothing", session.Name);
            return false;
        }

        if (GetOpenTicket(player) is { } open)
        {
            if (!Clean(text, MaxLength, out _, out _))
            {
                StaffRefusal(player, "wg-mhelp-ahelp-send-failed", session.Name);
                return false;
            }

            // Set before posting, so responders get the flag with the line; posting writes it with the ticket state.
            var wasFromAhelp = open.FromAhelp;
            open.FromAhelp = true;
            if (!PostAsPlayer(session, text))
            {
                open.FromAhelp = wasFromAhelp;
                StaffRefusal(player, "wg-mhelp-ahelp-send-failed", session.Name);
                return false;
            }

            Update(open);
        }
        else if (Open(session, text, null, false, fromAhelp: true) is var result and not MentorHelpOpenResult.Opened)
        {
            StaffRefusal(player, result switch
            {
                MentorHelpOpenResult.Disabled => "wg-mhelp-disabled",
                MentorHelpOpenResult.Muted => "wg-mhelp-ahelp-send-muted",
                _ => "wg-mhelp-ahelp-send-failed",
            }, session.Name);
            return false;
        }

        _bwoink.PostAHelpNote(player,
            Loc.GetString("wg-mhelp-ahelp-sent", ("admin", staff.Name)),
            Loc.GetString("wg-mhelp-from-ahelp"));
        _bwoink.ResolveAHelp(staff, player);
        Notice(player, Loc.GetString("wg-mhelp-from-ahelp"), open: true);

        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: Staff {staff:player} sent the ahelp of {session:asker} to Mentor Help");
        return true;
    }

    /// <summary>Tells staff in the player's ahelp, where they pressed the button, why it didn't go to Mentor Help.</summary>
    private void StaffRefusal(NetUserId player, string reason, string? name = null)
    {
        _bwoink.PostAHelpNote(player, Loc.GetString(reason, ("player", name ?? string.Empty)), null);
    }

    private string Tag(MentorTicket ticket)
    {
        return Loc.GetString("wg-mhelp-ahelp-tag", ("ticket", ticket.Id));
    }

    /// <summary>The conversation as staff see it: the asker by character and username, responders by username.</summary>
    private string Transcript(MentorTicket ticket)
    {
        var lines = ticket.Lines.Select(l => l.Role switch
        {
            MentorSenderRole.Player => Loc.GetString("wg-mhelp-transcript-asker",
                ("character", ticket.CharacterName), ("username", ticket.PlayerName), ("text", l.Text)),
            MentorSenderRole.System => l.Text,
            _ => Loc.GetString("wg-mhelp-transcript-responder", ("sender", l.SenderName), ("text", l.Text)),
        });

        return string.Join("\n", lines);
    }

    #endregion

    #region Closing and timers

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        FlushResponderRefresh();

        var now = _timing.RealTime;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;

        var fallback = TimeSpan.FromMinutes(_cfg.GetCVar(MentorHelpCVars.FallbackMinutes));
        var idle = TimeSpan.FromMinutes(_cfg.GetCVar(MentorHelpCVars.IdleCloseMinutes));
        var claim = TimeSpan.FromMinutes(_cfg.GetCVar(MentorHelpCVars.ClaimMinutes));

        foreach (var ticket in _tickets.Values.ToList())
        {
            if (ticket.Closed)
            {
                if (!ticket.Archived && now - ticket.ClosedTime >= ReopenWindow)
                    Archive(ticket);

                continue;
            }

            if (ticket.Typing.Count > 0)
            {
                var before = ticket.Typing.Count;
                foreach (var (user, until) in ticket.Typing.ToList())
                {
                    if (until <= now)
                        ticket.Typing.Remove(user);
                }

                if (ticket.Typing.Count != before)
                    PublishTyping(ticket);
            }

            if (ticket.Claimer == null && !ticket.Answered && now - ticket.FallbackFrom >= fallback)
                Fallback(ticket);
            else if (ticket.Claimer != null && claim > TimeSpan.Zero && ticket.AwaitingSince is { } waiting && now - waiting >= claim)
                ReleaseStaleClaim(ticket);
            else if (now - ticket.LastMessageTime >= idle)
                // A question marked answered, reopened and left to idle keeps its answer's credit.
                Close(ticket, ticket.WasResolved && ticket.Answered ? MentorCloseReason.Resolved : MentorCloseReason.Idle, null);
        }
    }

    /// <summary>
    /// The claimer let the player wait past the claim time: the ticket goes back to the queue for every responder, and
    /// an unanswered one gets a fresh fallback window before it goes to staff.
    /// </summary>
    private void ReleaseStaleClaim(MentorTicket ticket)
    {
        var from = ticket.ClaimerName;
        SetClaimer(ticket, null, null);
        ticket.FallbackFrom = _timing.RealTime;
        _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
            $"Mentor Help: ticket #{ticket.Id} of {ticket.PlayerName} released from {from}: the player waited past the claim time");
        Publish(ticket, alert: true, everyone: true);
    }

    /// <summary>Closes a ticket and tells the asker.</summary>
    public void Close(MentorTicket ticket, MentorCloseReason reason, ICommonSession? by)
    {
        if (ticket.Closed)
            return;

        ticket.Closed = true;
        ticket.CloseReason = reason;
        ticket.WasResolved |= reason == MentorCloseReason.Resolved;
        ticket.Typing.Clear();
        ticket.ClosedTime = _timing.RealTime;
        ticket.ClosedAt = DateTime.UtcNow;
        Update(ticket);
        if (ticket.Claimer is { } claimer && (reason == MentorCloseReason.Resolved || reason == MentorCloseReason.Player && ticket.Answered))
            _ = PromoteAfterWrites(ticket, claimer);

        var notice = reason switch
        {
            MentorCloseReason.Idle => ticket.Answered ? "wg-mhelp-idle-closed-answered" : "wg-mhelp-idle-closed",
            MentorCloseReason.Resolved when by == null => "wg-mhelp-idle-closed-answered",
            MentorCloseReason.RoundEnd => "wg-mhelp-round-closed",
            MentorCloseReason.Fallback => "wg-mhelp-fallback",
            MentorCloseReason.Escalated => "wg-mhelp-escalated-player",
            _ => null,
        };

        if (notice != null)
            Notice(ticket.Player, Loc.GetString(notice));

        if (by != null)
        {
            var who = by.UserId == ticket.Player ? "asker" : Role(by);
            _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
                $"Mentor Help: {who} {by:player} closed ticket #{ticket.Id} of {ticket.PlayerName} ({ReasonToDb(reason)})");
        }
        else
        {
            _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
                $"Mentor Help: ticket #{ticket.Id} of {ticket.PlayerName} closed ({ReasonToDb(reason)})");
        }
        _discord.Closed(ticket);
        Publish(ticket);
        TicketClosed?.Invoke(ticket);
        TrimClosed();
    }

    /// <summary>Forgets the oldest closed tickets past <see cref="MaxKeptClosed"/>.</summary>
    private void TrimClosed()
    {
        var closed = _tickets.Values.Where(t => t.Closed).ToList();
        if (closed.Count <= MaxKeptClosed)
            return;

        foreach (var ticket in closed.OrderBy(t => t.ClosedTime).ThenBy(t => t.Id).Take(closed.Count - MaxKeptClosed))
        {
            Drop(ticket);
        }
    }

    /// <summary>
    /// A closed ticket passed the reopen window: it leaves the queues of responders who had no part in it, and the
    /// asker's window shows the question form again, with it among their earlier questions.
    /// </summary>
    private void Archive(MentorTicket ticket)
    {
        ticket.Archived = true;
        foreach (var user in ticket.SentTo.ToList())
        {
            var connected = _players.TryGetSessionById(user, out var session) && session.Status == SessionStatus.InGame;
            if (connected && CanList(session!, ticket))
                continue;

            ticket.SentTo.Remove(user);
            if (connected)
                RaiseNetworkEvent(new WGMentorHelpTicketRemovedEvent { Id = ticket.Id }, session!);
        }

        if (GetLatestTicket(ticket.Player) == ticket)
            SendPlayerState(ticket.Player, history: true);
    }

    /// <summary>Nobody claimed it in time: the question goes to staff as a Gameplay ahelp, tagged with the ticket.</summary>
    private void Fallback(MentorTicket ticket)
    {
        var question = string.Join("\n", ticket.Lines
            .Where(l => l.Role == MentorSenderRole.Player)
            .Select(l => l.Text));

        _players.TryGetSessionById(ticket.Player, out var session);
        _bwoink.SendFromMentorHelp(ticket.Player, ticket.PlayerName, session?.Channel, $"{Tag(ticket)} {question}", AHelpCategory.Gameplay);
        Close(ticket, MentorCloseReason.Fallback, null);
        OpenAHelp(ticket.Player, null);
    }

    /// <summary>
    /// A question went to staff: the asker's ahelp opens on their ticket, and so does the panel of the staff member who
    /// sent it, when they are staff who may answer it.
    /// </summary>
    private void OpenAHelp(NetUserId player, ICommonSession? sender)
    {
        var ev = new WGMentorHelpOpenAHelpEvent { Player = player };
        if (_players.TryGetSessionById(player, out var asker) && asker.Status == SessionStatus.InGame)
            RaiseNetworkEvent(ev, asker);

        if (sender != null && sender.UserId != player && sender.Status == SessionStatus.InGame
            && IsStaff(sender) && _bwoink.WGCanAnswer(sender, player))
        {
            RaiseNetworkEvent(ev, sender);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        foreach (var ticket in _tickets.Values.ToList())
        {
            Close(ticket, MentorCloseReason.RoundEnd, null);
            Drop(ticket);
        }

        _lastOpened.Clear();
    }

    private bool CanReopen(MentorTicket ticket)
    {
        return ticket.CloseReason is MentorCloseReason.Resolved or MentorCloseReason.Player or MentorCloseReason.Idle
               && _timing.RealTime - ticket.ClosedTime < ReopenWindow;
    }

    /// <summary>Forgets a closed ticket and takes it out of every window.</summary>
    private void Drop(MentorTicket ticket)
    {
        if (!_tickets.Remove(ticket.Id))
            return;

        foreach (var user in ticket.SentTo)
        {
            if (_players.TryGetSessionById(user, out var session) && session.Status == SessionStatus.InGame)
                RaiseNetworkEvent(new WGMentorHelpTicketRemovedEvent { Id = ticket.Id }, session);
        }

        ticket.SentTo.Clear();
        SendPlayerState(ticket.Player, history: true);
    }

    #endregion

    #region Sending

    /// <summary>
    /// Sends a ticket to its asker and to every responder who may see it; takes it from those who no longer may. A
    /// responder who already has it and gets one new line gets that line alone. With <paramref name="alert"/> the
    /// claimer and the responders who wrote in it hear it; with <paramref name="everyone"/> (a new or released
    /// question) every responder who sees it does. With <paramref name="history"/> the asker gets their earlier
    /// questions again too.
    /// </summary>
    private void Publish(MentorTicket ticket, bool alert = false, bool everyone = false, bool history = false)
    {
        var added = ticket.NewLines == 1 ? ticket.Lines[^1] : null;
        ticket.NewLines = 0;

        // The asker's window shows their latest question; an earlier one changes only their history.
        if (history || GetLatestTicket(ticket.Player) == ticket)
            SendPlayerState(ticket.Player, history);

        foreach (var session in _players.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (CanList(session, ticket))
            {
                var alertThis = alert && (everyone || ticket.Claimer == session.UserId || ticket.Participants.Contains(session.UserId));
                var view = ResponderView(ticket, session);
                if (added != null && ticket.SentTo.Contains(session.UserId) && view.Lines.Count > 0
                    && view.Lines[^1] is { } last && last.SentAt == added.SentAt && last.Text == added.Text)
                {
                    view.Lines = new List<MentorHelpLine>();
                    RaiseNetworkEvent(new WGMentorHelpTicketLineEvent { Ticket = view, Line = last, Alert = alertThis }, session);
                    continue;
                }

                ticket.SentTo.Add(session.UserId);
                RaiseNetworkEvent(new WGMentorHelpTicketEvent { Ticket = view, Alert = alertThis }, session);
            }
            else if (ticket.SentTo.Remove(session.UserId))
            {
                RaiseNetworkEvent(new WGMentorHelpTicketRemovedEvent { Id = ticket.Id }, session);
            }
        }
    }

    /// <summary>Sends who is typing in a ticket to its asker and the responders who have it, without the conversation.</summary>
    private void PublishTyping(MentorTicket ticket)
    {
        if (_players.TryGetSessionById(ticket.Player, out var asker) && asker.Status == SessionStatus.InGame)
        {
            RaiseNetworkEvent(new WGMentorHelpTypingEvent
            {
                Id = ticket.Id,
                Own = true,
                ResponderTyping = ticket.Typing.Keys.Any(u => u != ticket.Player),
            }, asker);
        }

        foreach (var user in ticket.SentTo)
        {
            if (!_players.TryGetSessionById(user, out var session) || session.Status != SessionStatus.InGame
                || !CanList(session, ticket))
            {
                continue;
            }

            // Named as the receiver's view names them; the view is built for that and thrown away.
            RaiseNetworkEvent(new WGMentorHelpTypingEvent { Id = ticket.Id, Typing = ResponderView(ticket, session).Typing }, session);
        }
    }

    /// <summary>
    /// Sends a player everything they may see: their own question and earlier ones this round and, as a responder, the
    /// queue with the closed tickets of the round they may still list.
    /// </summary>
    public void SendState(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame)
            return;

        RaiseNetworkEvent(PlayerState(session.UserId, history: true), session);

        var snapshot = new WGMentorHelpSnapshotEvent
        {
            Responder = IsResponder(session),
            Staff = IsStaff(session),
        };

        foreach (var ticket in _tickets.Values.OrderBy(t => t.Id))
        {
            if (CanList(session, ticket))
            {
                ticket.SentTo.Add(session.UserId);
                snapshot.Tickets.Add(ResponderView(ticket, session));
            }
            else
            {
                ticket.SentTo.Remove(session.UserId);
            }
        }

        RaiseNetworkEvent(snapshot, session);
    }

    private void SendPlayerState(NetUserId player, bool history)
    {
        if (_players.TryGetSessionById(player, out var asker) && asker.Status == SessionStatus.InGame)
            RaiseNetworkEvent(PlayerState(player, history), asker);
    }

    /// <summary>
    /// The asker's state: the question their window shows and, with <paramref name="history"/>, their other questions
    /// this round, newest first (at most <see cref="MaxHistory"/>).
    /// </summary>
    private WGMentorHelpPlayerStateEvent PlayerState(NetUserId player, bool history)
    {
        var current = GetCurrentTicket(player);
        var state = new WGMentorHelpPlayerStateEvent { Ticket = current == null ? null : PlayerView(current) };
        if (!history)
            return state;

        state.History = _tickets.Values
            .Where(t => t.Player == player && t.Closed && t != current)
            .OrderByDescending(t => t.Id)
            .Take(MaxHistory)
            .Select(PlayerView)
            .ToList();
        return state;
    }

    /// <summary>The asker's view: responders are only a role and a number, notes for responders are left out.</summary>
    public MentorHelpPlayerTicket PlayerView(MentorTicket ticket)
    {
        var view = new MentorHelpPlayerTicket
        {
            Id = ticket.Id,
            Status = ticket.Status,
            CloseReason = ticket.CloseReason,
            Topic = ticket.Topic,
            ClosedAt = ticket.ClosedAt,
            Answered = ticket.Answered,
            Rated = ticket.Rating != null && !ticket.MayRateAgain,
            Reported = ticket.Reported,
            ResponderTyping = ticket.Typing.Keys.Any(u => u != ticket.Player),
            ReopenUntil = ticket.Closed && CanReopen(ticket) ? ticket.ClosedAt + ReopenWindow : null,
        };

        foreach (var line in ticket.Lines.Where(l => !l.RespondersOnly))
        {
            var own = line.Sender == ticket.Player;
            view.Lines.Add(new MentorHelpLine
            {
                Role = AskerRole(line),
                Sender = line.Role switch
                {
                    MentorSenderRole.System => string.Empty,
                    _ when own => Loc.GetString("wg-mhelp-sender-you"),
                    _ => AskerSender(line),
                },
                Text = line.Text,
                SentAt = line.SentAt,
                Own = own,
            });
        }

        return view;
    }

    /// <summary>
    /// A line's role as the asker is told it: Staff answer as "Mentor" unless they chose otherwise, and the asker's
    /// client isn't told which they were.
    /// </summary>
    private static MentorSenderRole AskerRole(MentorTicketLine line)
    {
        return line.Role == MentorSenderRole.Staff && !line.ShownAsStaff ? MentorSenderRole.Mentor : line.Role;
    }

    /// <summary>Who wrote a reply, as the asker is told it.</summary>
    private string AskerSender(MentorTicketLine line)
    {
        return Loc.GetString(line.ShownAsStaff ? "wg-mhelp-sender-staff-numbered" : "wg-mhelp-sender-mentor-numbered",
            ("number", line.ResponderNumber));
    }

    /// <summary>Whether askers see this member of Staff as Staff: only when they chose it, and never in stealth.</summary>
    private bool ShowsAsStaff(ICommonSession session)
    {
        return IsStaff(session) && _admin.GetAdminData(session) is { Stealth: false }
               && _netCfg.GetClientCVar(session.Channel, MentorHelpCVars.ShowStaff);
    }

    /// <summary>
    /// A responder's view: the asker by character name (and username for staff), responders by username. A
    /// responder's own question is named as the asker sees it, without the notes for responders.
    /// </summary>
    public MentorHelpTicketView ResponderView(MentorTicket ticket, ICommonSession receiver)
    {
        var mine = receiver.UserId == ticket.Player;
        var staff = IsStaff(receiver);
        _players.TryGetSessionById(ticket.Player, out var asker);
        var reopen = ticket.Closed && !mine && _timing.RealTime - ticket.ClosedTime < ReopenWindow
                     && ticket.CloseReason != MentorCloseReason.RoundEnd
                     && (staff || ClaimerMayReopen(ticket, receiver));
        // A mentor who reads a spoiler-safe question may join the round later, so only staff learn who asked it. The
        // asker reading their own sees their character.
        var askerName = ticket.Secret && !staff && !mine ? Loc.GetString("wg-mhelp-asker-secret") : ticket.CharacterName;

        var view = new MentorHelpTicketView
        {
            Id = ticket.Id,
            Status = ticket.Status,
            CloseReason = ticket.CloseReason,
            Asker = askerName,
            AskerUsername = staff ? ticket.PlayerName : null,
            AskerId = staff ? ticket.Player : null,
            AskerInLobby = asker == null || !InRound(asker),
            Topic = ticket.Topic,
            Secret = ticket.Secret,
            Newbie = ticket.Newbie,
            FromAhelp = ticket.FromAhelp,
            Crew = !mine && !ticket.Secret && asker != null && SameGrid(asker, receiver),
            OpenedAt = ticket.OpenedAt,
            ClaimedBy = mine && ticket.Claimer != null ? Loc.GetString("wg-mhelp-sender-mentor") : ticket.ClaimerName,
            ClaimedByMe = ticket.Claimer == receiver.UserId,
            Rating = ticket.Rating,
            Mine = mine,
            ReopenUntil = reopen ? ticket.ClosedAt + ReopenWindow : null,
        };

        // The claimer and staff hand a ticket on, as may anyone while it's unclaimed: to whoever else may answer it.
        // Staff in stealth are listed only to other staff.
        if (!mine && !ticket.Closed && (ticket.Claimer == null || ticket.Claimer == receiver.UserId || staff))
        {
            foreach (var other in _players.Sessions)
            {
                if (other != receiver && other.Status == SessionStatus.InGame && other.UserId != ticket.Claimer
                    && CanSee(other, ticket) && (staff || _admin.GetAdminData(other) is not { Stealth: true }))
                {
                    view.HandTo.Add(other.Name);
                }
            }

            view.HandTo.Sort(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var user in ticket.Typing.Keys)
        {
            if (user == receiver.UserId)
                continue;

            if (user == ticket.Player)
                view.Typing.Add(askerName);
            else if (mine)
                view.Typing.Add(Loc.GetString("wg-mhelp-sender-mentor"));
            else if (_players.TryGetSessionById(user, out var typer))
                view.Typing.Add(typer.Name);
        }

        foreach (var line in ticket.Lines)
        {
            if (mine && line.RespondersOnly)
                continue;

            view.Lines.Add(new MentorHelpLine
            {
                Role = mine ? AskerRole(line) : line.Role,
                Sender = line.Role switch
                {
                    MentorSenderRole.System => string.Empty,
                    MentorSenderRole.Player when mine => Loc.GetString("wg-mhelp-sender-you"),
                    MentorSenderRole.Player => askerName,
                    _ when mine => AskerSender(line),
                    _ => line.SenderName,
                },
                Text = line.Text,
                SentAt = line.SentAt,
                Own = line.Sender == receiver.UserId,
            });
        }

        return view;
    }

    /// <summary>A notice for the player's Mentor Help window; <paramref name="open"/> opens it (a hand-off from the ahelp).</summary>
    private void Notice(NetUserId user, string text, bool open = false)
    {
        if (_players.TryGetSessionById(user, out var session) && session.Status == SessionStatus.InGame)
            RaiseNetworkEvent(new WGMentorHelpNoticeEvent { Text = text, Open = open }, session);
    }

    #endregion

    #region Database

    private void Insert(MentorTicket ticket)
    {
        var row = new WolfgateMentorTicket
        {
            RoundId = _ticker.RoundId,
            PlayerUserId = ticket.Player.UserId,
            CharacterName = StoredName(ticket),
            Topic = ticket.Topic,
            SecretRole = ticket.Secret,
            Newbie = ticket.Newbie,
            FromAhelp = ticket.FromAhelp,
            OpenedAt = ticket.OpenedAt,
        };

        ticket.Writes = InsertAsync(ticket, row);
    }

    /// <summary>The character name as the ticket row can hold it.</summary>
    private static string StoredName(MentorTicket ticket)
    {
        return ticket.CharacterName.Length <= CharacterNameLength
            ? ticket.CharacterName
            : ticket.CharacterName[..CharacterNameLength];
    }

    /// <summary>
    /// Writes the ticket's row, retrying a failed insert: quickly at first, then once a minute. The writes queued
    /// behind it wait, so none is lost while it retries. After <see cref="InsertGiveUp"/> tries it gives up, and the
    /// ticket's writes with it. Before each retry it looks for a row an uncertain earlier attempt may have committed,
    /// so a ticket is never stored twice.
    /// </summary>
    private async Task InsertAsync(MentorTicket ticket, WolfgateMentorTicket row)
    {
        for (var attempt = 1; attempt <= InsertGiveUp; attempt++)
        {
            try
            {
                row.ServerId ??= (await _serverEntry.ServerEntity).Id;
                if (attempt > 1)
                {
                    var existing = await _db.GetMentorTicketsAsync(row.PlayerUserId, null, row.OpenedAt.AddSeconds(-1), 10);
                    if (existing.FirstOrDefault(t => Math.Abs((t.OpenedAt - row.OpenedAt).TotalMilliseconds) < 1) is { } found)
                    {
                        ticket.DbId = found.Id;
                        return;
                    }
                }

                row.Id = 0;
                ticket.DbId = await _db.AddMentorTicketAsync(row);
                return;
            }
            catch (Exception e)
            {
                // Log each failure in the quick phase, then only every tenth slow retry.
                if (attempt <= InsertAttempts || attempt % 10 == 0)
                    Log.Error($"Could not store mentor ticket #{ticket.Id} (attempt {attempt}): {e}");
            }

            if (attempt < InsertGiveUp)
                await Task.Delay(attempt < InsertAttempts ? InsertRetryDelay : InsertSlowRetryDelay);
        }

        Log.Error($"Gave up storing mentor ticket #{ticket.Id} after {InsertGiveUp} tries; its messages and changes are not stored");
    }

    /// <summary>
    /// Stores a row for something a mentor did in a ticket other than writing in it (a watch, a critter visit), for the
    /// leaderboard and the transcript. Its role is the kind ("watch", "critter"); the asker and responders don't see it.
    /// </summary>
    public void RecordVisit(MentorTicket ticket, NetUserId mentor, string role, string text)
    {
        var sentAt = DateTime.UtcNow;
        Write(ticket, id => _db.AddMentorTicketMessageAsync(new WolfgateMentorTicketMessage
        {
            TicketId = id,
            SenderUserId = mentor.UserId,
            SenderRole = role,
            Text = text,
            SentAt = sentAt,
        }));
    }

    /// <summary>Queues a write that needs the ticket's row id, after the writes before it.</summary>
    private void Write(MentorTicket ticket, Func<int, Task> write)
    {
        ticket.Writes = Chain(ticket, ticket.Writes, write);
    }

    private async Task Chain(MentorTicket ticket, Task before, Func<int, Task> write)
    {
        await before;
        if (ticket.DbId is not { } id)
            return;

        try
        {
            await write(id);
        }
        catch (Exception e)
        {
            Log.Error($"Could not write mentor ticket #{ticket.Id}: {e}");
        }
    }

    /// <summary>Checks the credited mentor for promotion once the ticket's state is in the database.</summary>
    private async Task PromoteAfterWrites(MentorTicket ticket, NetUserId mentor)
    {
        try
        {
            await ticket.Writes;
        }
        catch (Exception)
        {
            // A failed write is logged where it happens; the count just misses this ticket.
        }

        await _mentors.CheckPromotionAsync(mentor);
    }

    private void Update(MentorTicket ticket)
    {
        var row = new WolfgateMentorTicket
        {
            CharacterName = StoredName(ticket),
            Topic = ticket.Topic,
            SecretRole = ticket.Secret,
            Newbie = ticket.Newbie,
            FromAhelp = ticket.FromAhelp,
            FirstAnswerAt = ticket.FirstAnswerAt,
            ClaimedBy = ticket.Claimer?.UserId,
            ClosedAt = ticket.ClosedAt,
            CloseReason = ticket.CloseReason is { } reason ? ReasonToDb(reason) : null,
            Rating = ticket.Rating,
            RatingComment = ticket.RatingComment,
        };

        Write(ticket, id =>
        {
            row.Id = id;
            return _db.UpdateMentorTicketAsync(row);
        });
    }

    private void AddLine(MentorTicket ticket, MentorSenderRole role, ICommonSession? sender, string text, bool respondersOnly = false)
    {
        if (sender != null)
            ticket.Typing.Remove(sender.UserId);

        var line = new MentorTicketLine
        {
            Role = role,
            Sender = sender?.UserId,
            SenderName = sender?.Name ?? string.Empty,
            Text = text,
            SentAt = DateTime.UtcNow,
            RespondersOnly = respondersOnly,
        };

        if (sender != null && !respondersOnly && role is MentorSenderRole.Mentor or MentorSenderRole.Staff)
            NumberReply(ticket, line, sender);

        ticket.Lines.Add(line);
        ticket.NewLines++;
        if (!respondersOnly)
            ticket.LastMessageTime = _timing.RealTime;

        if (sender != null && role is MentorSenderRole.Mentor or MentorSenderRole.Staff)
            ticket.Participants.Add(sender.UserId);

        _discord.Line(ticket, line);

        Write(ticket, id => _db.AddMentorTicketMessageAsync(new WolfgateMentorTicketMessage
        {
            TicketId = id,
            SenderUserId = line.Sender?.UserId,
            // A note for responders is stored apart from replies, so a transcript can tell them apart.
            SenderRole = respondersOnly ? "note" : RoleToDb(role),
            Text = line.Text,
            SentAt = line.SentAt,
        }));
    }

    /// <summary>Sets what the asker sees beside a reply: the writer's number, from their first reply on, and Mentor or Staff.</summary>
    private void NumberReply(MentorTicket ticket, MentorTicketLine line, ICommonSession sender)
    {
        if (!ticket.ResponderNumbers.TryGetValue(sender.UserId, out var number))
            ticket.ResponderNumbers[sender.UserId] = number = ticket.ResponderNumbers.Count + 1;

        line.ResponderNumber = number;
        line.ShownAsStaff = ShowsAsStaff(sender);
    }

    public static string ReasonToDb(MentorCloseReason reason)
    {
        return reason switch
        {
            MentorCloseReason.Resolved => "resolved",
            MentorCloseReason.Player => "player",
            MentorCloseReason.Idle => "idle",
            MentorCloseReason.RoundEnd => "round_end",
            MentorCloseReason.Escalated => "escalated",
            _ => "fallback",
        };
    }

    private static string RoleToDb(MentorSenderRole role)
    {
        return role switch
        {
            MentorSenderRole.Mentor => "mentor",
            MentorSenderRole.Staff => "staff",
            MentorSenderRole.System => "system",
            _ => "player",
        };
    }

    #endregion

    #region Helpers

    private void SetClaimer(MentorTicket ticket, NetUserId? user, string? name)
    {
        ticket.Claimer = user;
        ticket.ClaimerName = name;

        // A new holder of a question still waiting for a reply has the claim time to give one.
        var waiting = ticket.Lines.LastOrDefault(l => !l.RespondersOnly)?.Role == MentorSenderRole.Player;
        ticket.AwaitingSince = user != null && waiting ? _timing.RealTime : null;
        Update(ticket);
    }

    /// <summary>Strips markup and trims; refuses empty or over-long text.</summary>
    private static bool Clean(string text, int max, out string clean, out MentorHelpOpenResult refusal)
    {
        clean = FormattedMessage.RemoveMarkupPermissive(text).Trim();
        refusal = MentorHelpOpenResult.Opened;

        if (clean.Length == 0)
        {
            refusal = MentorHelpOpenResult.Empty;
            return false;
        }

        if (clean.Length > max)
        {
            refusal = MentorHelpOpenResult.TooLong;
            return false;
        }

        return true;
    }

    /// <summary>
    /// The name mentors see: the character the player is playing (a ghost keeps it), or the one selected in the lobby.
    /// </summary>
    private string CharacterName(ICommonSession session)
    {
        if (_mind.TryGetMind(session, out _, out var mind) && !string.IsNullOrWhiteSpace(mind.CharacterName))
            return mind.CharacterName;

        // Never the username: preferences can still be loading just after a player connects.
        var prefs = _prefs.GetPreferencesOrNull(session.UserId);
        return prefs?.SelectedCharacter.Name is { Length: > 0 } name ? name : Loc.GetString("wg-mhelp-asker-unknown");
    }

    private bool SameGrid(ICommonSession a, ICommonSession b)
    {
        if (!InRound(a) || !InRound(b))
            return false;

        var gridA = Transform(a.AttachedEntity!.Value).GridUid;
        return gridA != null && gridA == Transform(b.AttachedEntity!.Value).GridUid;
    }

    #endregion

    #region Events

    private void OnOpenRequest(WGMentorHelpOpenRequest ev, EntitySessionEventArgs args)
    {
        if (!CountRequest(args.SenderSession))
            return;

        var result = Open(args.SenderSession, ev.Text, ev.Topic, ev.Secret);
        var refusal = result switch
        {
            MentorHelpOpenResult.AlreadyOpen => Loc.GetString("wg-mhelp-one-open"),
            MentorHelpOpenResult.TooLong => Loc.GetString("wg-mhelp-too-long", ("max", MaxLength)),
            MentorHelpOpenResult.Muted => Loc.GetString("wg-mhelp-muted"),
            MentorHelpOpenResult.Cooldown => Loc.GetString("wg-mhelp-cooldown",
                ("seconds", _cfg.GetCVar(MentorHelpCVars.TicketCooldown))),
            MentorHelpOpenResult.Disabled => Loc.GetString("wg-mhelp-disabled"),
            MentorHelpOpenResult.Empty => Loc.GetString("wg-mhelp-empty"),
            _ => null,
        };

        if (refusal != null)
            Notice(args.SenderSession.UserId, refusal);
    }

    private void OnPostRequest(WGMentorHelpPostRequest ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!CountRequest(session))
            return;

        // A muted asker can't add to an open question either.
        if (ev.TicketId == null && IsMuted(session.UserId))
        {
            Notice(session.UserId, Loc.GetString("wg-mhelp-muted"));
            return;
        }

        var posted = ev.TicketId is { } id ? PostAsResponder(session, id, ev.Text) : PostAsPlayer(session, ev.Text);
        if (posted)
            return;

        var ticket = ev.TicketId is { } target ? _tickets.GetValueOrDefault(target) : GetOpenTicket(session.UserId);
        if (PostRefusal(ticket, ev.Text) is { } refusal)
            Notice(session.UserId, refusal);
        else if (ev.TicketId == null && ticket == null && GetLatestTicket(session.UserId) is { Closed: true })
            Notice(session.UserId, Loc.GetString("wg-mhelp-reply-not-reopened"));
    }

    /// <summary>
    /// Why a post in a ticket was turned down, to tell its sender: the text, or a full ticket. Null when it was
    /// anything else (a ticket gone or out of reach), which says nothing.
    /// </summary>
    public string? PostRefusal(MentorTicket? ticket, string text)
    {
        if (!Clean(text, MaxLength, out _, out var why))
            return why == MentorHelpOpenResult.TooLong ? Loc.GetString("wg-mhelp-too-long", ("max", MaxLength)) : Loc.GetString("wg-mhelp-empty");

        return ticket is { Closed: false } && ticket.Lines.Count >= MaxLines ? Loc.GetString("wg-mhelp-full") : null;
    }

    private void OnActionRequest(WGMentorHelpActionRequest ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!CountRequest(session))
            return;

        switch (ev.Action)
        {
            case MentorHelpAction.Claim:
                Claim(session, ev.TicketId);
                break;
            case MentorHelpAction.Unclaim:
                Unclaim(session, ev.TicketId);
                break;
            case MentorHelpAction.TakeOver:
                TakeOver(session, ev.TicketId, ev.Note);
                break;
            case MentorHelpAction.Transfer when ev.Target != null:
                if (!Transfer(session, ev.TicketId, ev.Target))
                    Notice(session.UserId, Loc.GetString("wg-mhelp-transfer-refused", ("target", ev.Target)));
                break;
            case MentorHelpAction.Resolve:
                Resolve(session, ev.TicketId);
                break;
            case MentorHelpAction.Escalate:
                Escalate(session, ev.TicketId);
                break;
            case MentorHelpAction.Reopen:
                if (!ReopenAsResponder(session, ev.TicketId))
                    Notice(session.UserId, Loc.GetString("wg-mhelp-reopen-refused"));
                break;
        }
    }

    private void OnFromAHelpRequest(WGMentorHelpFromAHelpRequest ev, EntitySessionEventArgs args)
    {
        if (CountRequest(args.SenderSession))
            OpenFromAHelp(args.SenderSession, ev.Player);
    }

    private void OnTypingRequest(WGMentorHelpTypingRequest ev, EntitySessionEventArgs args)
    {
        if (CountRequest(args.SenderSession, quiet: true))
            SetTyping(args.SenderSession, ev.TicketId, ev.Typing);
    }

    /// <summary>Marks a player as typing in a ticket, or not; null for their own. Lasts a few seconds without renewal.</summary>
    public void SetTyping(ICommonSession session, int? ticketId, bool typing)
    {
        var ticket = ticketId is { } id
            ? _tickets.GetValueOrDefault(id) is { } t && CanSee(session, t) ? t : null
            : GetOpenTicket(session.UserId);

        if (ticket == null || ticket.Closed)
            return;

        bool changed;
        if (typing)
        {
            changed = !ticket.Typing.ContainsKey(session.UserId);
            ticket.Typing[session.UserId] = _timing.RealTime + TypingTimeout;
        }
        else
        {
            changed = ticket.Typing.Remove(session.UserId);
        }

        if (changed)
            PublishTyping(ticket);
    }

    private void OnPlayerActionRequest(WGMentorHelpPlayerActionRequest ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!CountRequest(session))
            return;

        switch (ev.Action)
        {
            case MentorHelpPlayerAction.End:
                End(session);
                break;
            case MentorHelpPlayerAction.Reopen:
                Reopen(session);
                break;
            case MentorHelpPlayerAction.Rate:
                Rate(session, ev.Up, ev.Comment);
                break;
            case MentorHelpPlayerAction.Report:
                Report(session);
                break;
        }
    }

    private void OnRefreshRequest(WGMentorHelpRefreshRequest ev, EntitySessionEventArgs args)
    {
        if (!CountRequest(args.SenderSession, quiet: true))
            return;

        SendState(args.SenderSession);
        StateRequested?.Invoke(args.SenderSession);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
        {
            SendState(args.Session);
            if (IsResponder(args.Session))
                RefreshOtherResponders(args.Session);
        }
        else if (args.NewStatus == SessionStatus.Disconnected)
        {
            ReleaseClaims(args.Session.UserId, null);
            // Only a responder leaving changes who others can hand to: someone who was being sent the queue.
            if (_tickets.Values.Any(t => t.SentTo.Contains(args.Session.UserId)))
                RefreshOtherResponders(args.Session);
        }
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        ReleaseClaims(args.Player.UserId, args.Player);
        SendState(args.Player);
        RefreshOtherResponders(args.Player);
    }

    private void OnMentorStatusChanged(ICommonSession session)
    {
        ReleaseClaims(session.UserId, session);
        SendState(session);
        RefreshOtherResponders(session);
    }

    /// <summary>
    /// Entering or leaving a body changes which spoiler-safe tickets a mentor may see; one they held and may no longer
    /// see goes back to the queue.
    /// </summary>
    private void OnAttachChanged(ICommonSession session)
    {
        if (!IsResponder(session))
            return;

        ReleaseClaims(session.UserId, session);
        SendState(session);
        RefreshOtherResponders(session);
    }

    /// <summary>
    /// Someone started or stopped answering, or now sees other tickets: every responder gets their queue again at the
    /// next tick, so who they can hand each ticket to stays current. Many changes in one tick (a round restart) send once.
    /// </summary>
    private void RefreshOtherResponders(ICommonSession changed)
    {
        _refreshResponders = true;
    }

    private void FlushResponderRefresh()
    {
        if (!_refreshResponders)
            return;

        _refreshResponders = false;
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame && IsResponder(session))
                SendState(session);
        }
    }

    /// <summary>
    /// Lets go of the tickets a player holds once they can no longer answer them (off duty, revoked, disconnected,
    /// lost the flag), so unanswered ones go back to the queue and the staff fallback.
    /// </summary>
    private void ReleaseClaims(NetUserId user, ICommonSession? session)
    {
        foreach (var ticket in _tickets.Values)
        {
            if (ticket.Closed || ticket.Claimer != user || session != null && CanSee(session, ticket))
                continue;

            SetClaimer(ticket, null, null);
            _adminLog.Add(LogType.WGMentorHelp, LogImpact.Low,
                $"Mentor Help: ticket #{ticket.Id} of {ticket.PlayerName} released, as its claimer can no longer answer");
            Publish(ticket);
        }
    }

    #endregion
}

using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Server._WG.Guidebook.Account;
using Content.Server._WG.UploadCache;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._WG.Guidebook.Editing;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Guidebook;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Guidebook.Editing;

/// <summary>How a review decision went.</summary>
public enum WGGuideDecideOutcome : byte
{
    Done,
    NotFound,

    /// <summary>Another decision on the same suggestion is under way.</summary>
    Busy,

    /// <summary>The suggestion's status doesn't allow this decision.</summary>
    WrongStatus,

    /// <summary>The page changed since the suggestion was written; it is now marked stale and can only be rejected.</summary>
    Stale,
}

/// <summary>A review decision's outcome and the suggestion's status after it.</summary>
public sealed record WGGuideDecision(WGGuideDecideOutcome Outcome, string Status, bool Live);

/// <summary>
/// Whether an account may suggest an edit: the block (None when it may), whether it reviews, whether it is staff (who
/// skip the playtime floor and the daily limit), playtime minutes still needed (0 for staff), suggestions left today
/// (-1 for staff), whether it agreed to the licence (null when unreadable), and whether editing is on.
/// </summary>
public sealed record WGGuideEditEligibility(WGGuideEditBlock Block, bool Reviewer, bool Staff, int MinutesLeft,
    int Remaining, bool? LicenseAgreed, bool Enabled);

/// <summary>A suggestion opened for review: its row, the shipped page's hash if known, and whether it is stale.</summary>
public sealed record WGGuideReviewOpen(WGGuideRevision Revision, string? ShippedHash, bool Stale);

/// <summary>
/// Suggested guidebook page edits: takes them from players past the playtime floor, a few a day each, and from active
/// admins without either limit; lets holders of <see cref="AdminFlags.Guidebook"/> approve or reject them; serves every approved edit to all clients through
/// <see cref="WGUploadCacheSystem"/> at <c>/Uploaded/guidebook/&lt;EntryId&gt;.md</c> (<c>.xml</c> for an old page);
/// and stops serving one whose shipped page changed (stale) or took it in (retired). Suggestions are whole page texts in
/// the format of the entry's own page, checked after they are turned into document markup.
/// </summary>
public sealed partial class WGGuideEditSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceManager _res = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private WGUploadCacheSystem _uploads = default!;
    [Dependency] private WGGuidebookAccountSystem _account = default!;

    /// <summary>How many contributor names a page's footer shows.</summary>
    public const int ContributorNames = 3;

    private const int ReviewListLimit = 200;
    private const int SupersededLimit = 200;

    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ContributorsInterval = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan OpenInterval = TimeSpan.FromSeconds(0.3);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(10);

    private enum Throttle : byte
    {
        Status,
        Draft,
        Contributors,
        List,
        Open,
        Check,
    }

    /// <summary>A page's served revision as this server knows it.</summary>
    private sealed record LiveEntry(int Id, string Status, string BaseHash, string Text, string TextHash);

    private readonly Dictionary<string, LiveEntry> _live = new();
    private readonly Dictionary<string, List<WGGuideRevisionAuthor>> _contributors = new();
    private readonly Dictionary<string, string?> _shipped = new();
    private readonly HashSet<int> _deciding = new();
    private readonly HashSet<NetUserId> _sending = new();
    private readonly Dictionary<(NetUserId, Throttle), TimeSpan> _next = new();
    private HashSet<string>? _locks;
    private bool? _canReadShipped;
    private int _pending;

    /// <summary>Done once the live revisions have been loaded and served at start.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Pending and stale suggestions, as last counted.</summary>
    public int PendingCount => _pending;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<WGGuideEditStatusRequestEvent>(OnStatusRequest);
        SubscribeNetworkEvent<WGGuideEditDraftRequestEvent>(OnDraftRequest);
        SubscribeNetworkEvent<WGGuideEditSubmitEvent>(OnSubmit);
        SubscribeNetworkEvent<WGGuideEditContributorsRequestEvent>(OnContributorsRequest);
        SubscribeNetworkEvent<WGGuideReviewListRequestEvent>(OnReviewListRequest);
        SubscribeNetworkEvent<WGGuideReviewOpenRequestEvent>(OnReviewOpen);
        SubscribeNetworkEvent<WGGuideReviewDecideEvent>(OnReviewDecide);
        SubscribeNetworkEvent<WGGuideReviewCheckEvent>(OnReviewCheck);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _next.Clear());
        _admins.OnPermsChanged += OnPermsChanged;

        Ready = LoadLiveAsync();
    }

    public override void Shutdown()
    {
        _admins.OnPermsChanged -= OnPermsChanged;
        base.Shutdown();
    }

    /// <summary>
    /// Where an entry's approved edit is served, relative to <c>/Uploaded</c>: <c>guidebook/&lt;EntryId&gt;.md</c> for a
    /// Markdown page, <c>.xml</c> for an old one, so the client reads it in the format of the entry's own page.
    /// </summary>
    public static ResPath UploadPath(GuideEntryPrototype entry)
    {
        return new ResPath("guidebook/" + WGGuideEditRules.UploadName(entry.ID, entry.Text));
    }

    /// <summary>The upload path of a page's approved edit by entry ID. A page with no prototype is taken as Markdown.</summary>
    public ResPath PageUploadPath(string page)
    {
        return _proto.TryIndex<GuideEntryPrototype>(page, out var entry)
            ? UploadPath(entry)
            : new ResPath("guidebook/" + page + ".md");
    }

    /// <summary>The path of an entry's shipped page file, such as <c>/ServerInfo/Guidebook/Medical/Medical.md</c>, or null.</summary>
    public ResPath? PagePath(string page)
    {
        return _proto.TryIndex<GuideEntryPrototype>(page, out var entry) ? entry.Text : null;
    }

    /// <summary>Whether suggestions to this entry are refused: lore and rule pages.</summary>
    public bool IsLocked(string page)
    {
        _locks ??= WGGuideEditLocks.Build(_proto);
        return _locks.Contains(page);
    }

    /// <summary>Whether this server has the shipped page files (a packaged server leaves out Resources/ServerInfo).</summary>
    public bool CanReadShipped
    {
        get
        {
            if (_canReadShipped is { } known)
                return known;

            var any = _proto.EnumeratePrototypes<GuideEntryPrototype>().FirstOrDefault();
            _canReadShipped = any != null && _res.ContentFileExists(any.Text);
            return _canReadShipped.Value;
        }
    }

    /// <summary>The content hash of a page's shipped text as this server reads it, or null when it can't.</summary>
    public string? ShippedHash(string page)
    {
        if (_shipped.TryGetValue(page, out var known))
            return known;

        string? hash = null;
        if (_proto.TryIndex<GuideEntryPrototype>(page, out var entry) && _res.TryContentFileRead(entry.Text, out var stream))
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            hash = WGGuideTextHash.ContentHash(reader.ReadToEnd());
        }

        _shipped[page] = hash;
        return hash;
    }

    /// <summary>The ID of the revision served for a page, or null.</summary>
    public int? LiveRevision(string page)
    {
        return _live.TryGetValue(page, out var live) ? live.Id : null;
    }

    #region Start

    private async Task LoadLiveAsync()
    {
        try
        {
            var live = await _db.GetGuidebookLiveRevisionsAsync();
            ResPath? lastPath = null;
            byte[]? lastData = null;

            foreach (var rev in live)
            {
                if (!_proto.HasIndex<GuideEntryPrototype>(rev.Page))
                    continue;

                if (await _db.GetGuidebookRevisionAsync(rev.Id) is not { } full)
                    continue;

                var textHash = WGGuideTextHash.ContentHash(rev.Text);
                switch (WGGuideEditRules.CheckLive(full.Status, rev.BaseHash, textHash, ShippedHash(rev.Page)))
                {
                    case WGGuideRevisionCheck.Stale:
                        await SetStatusKeepingReview(full, WGGuideRevisionStatusIds.Stale);
                        await _db.SetGuidebookRevisionLiveAsync(rev.Id, false);
                        Log.Info($"Guidebook edit #{rev.Id} to {rev.Page} is stale: the shipped page changed.");
                        continue;
                    case WGGuideRevisionCheck.Retire:
                        await _db.SetGuidebookRevisionLiveAsync(rev.Id, false);
                        Log.Info($"Guidebook edit #{rev.Id} to {rev.Page} retired: the shipped page holds it.");
                        continue;
                }

                _live[rev.Page] = new LiveEntry(rev.Id, full.Status, rev.BaseHash, rev.Text, textHash);
                lastPath = PageUploadPath(rev.Page);
                lastData = Encoding.UTF8.GetBytes(rev.Text);
                _uploads.Load(lastPath.Value, lastData);
            }

            // One list to everyone already here; later joiners get it in the lobby.
            if (lastPath is { } path && lastData != null)
                _uploads.Put(path, lastData);

            await RefreshPendingAsync();
        }
        catch (Exception e)
        {
            Log.Error($"Could not load the live guidebook edits: {e}");
        }
    }

    #endregion

    #region Suggestions

    /// <summary>
    /// Stores a suggestion after the session checks: the text is cleaned to LF, checked and stored pending. Returns its
    /// number, or 0 and the Fluent id of why it was refused.
    /// </summary>
    public async Task<(int Id, string? Error)> StoreSuggestionAsync(Guid user, string authorName, string page, string text,
        string summary, string? clientShippedHash)
    {
        if (!_cfg.GetCVar(WGGuideEditCVars.Enabled))
            return (0, "wg-guidebook-edit-error-disabled");

        if (!_proto.TryIndex<GuideEntryPrototype>(page, out var entry))
            return (0, "wg-guidebook-edit-error-unknown-page");

        if (IsLocked(page))
            return (0, "wg-guidebook-edit-error-locked");

        var clean = WGGuideEditRules.Clean(text, WGGuideEditRules.MaxTextBytes + 1, true);
        var cleanSummary = WGGuideEditRules.Clean(summary, WGGuideEditRules.MaxSummary + 1, false);
        var original = _live.TryGetValue(page, out var live) ? live.Text : ShippedText(page) ?? string.Empty;
        if (WGGuideEditRules.Validate(clean, original, cleanSummary) is { } problem)
            return (0, problem);

        // The server has no controls, so tag names go unchecked here; the client's preview checks them.
        if (WGGuideEditRules.CheckMarkup(clean, entry.Text) is { } broken)
            return (0, broken);

        var baseHash = ShippedHash(page);
        if (baseHash == null && WGGuideTextHash.IsHash(clientShippedHash))
            baseHash = clientShippedHash;
        if (baseHash == null)
            return (0, "wg-guidebook-edit-error-failed");

        var id = await _db.AddGuidebookRevisionAsync(new WolfgateGuidebookRevision
        {
            Page = page,
            AuthorUserId = user,
            AuthorName = WGGuideEditRules.Clean(authorName, WGGuideEditRules.MaxName, false),
            BaseHash = baseHash,
            Text = clean,
            Summary = cleanSummary,
            Status = WGGuideRevisionStatusIds.Pending,
            Created = DateTime.UtcNow,
        });

        Log.Info($"{authorName} suggested guidebook edit #{id} to {page}: {cleanSummary}");
        await RefreshPendingAsync();
        return (id, null);
    }

    /// <summary>
    /// Whether an account may suggest an edit now, by the checks a suggestion from the game gets. Works for a player who
    /// is offline: their playtime and admin status then come from the database.
    /// </summary>
    public async Task<WGGuideEditEligibility> EligibilityAsync(Guid userId)
    {
        var user = new NetUserId(userId);
        var enabled = _cfg.GetCVar(WGGuideEditCVars.Enabled);
        var minutes = _cfg.GetCVar(WGGuideEditCVars.MinPlaytimeMinutes);
        var limit = _cfg.GetCVar(WGGuideEditCVars.DailyLimit);

        bool reviewer;
        bool staff;
        TimeSpan? playtime = null;
        if (_players.TryGetSessionById(user, out var session) && session.Status != SessionStatus.Disconnected)
        {
            reviewer = _admins.HasAdminFlag(session, AdminFlags.Guidebook);
            staff = _admins.IsAdmin(session);
            playtime = Playtime(session);
        }
        else
        {
            (staff, reviewer) = await StoredAdminAsync(user);
        }

        if (!staff && playtime == null)
            playtime = await StoredPlaytimeAsync(userId);

        var sent = staff ? 0 : await CountTodayAsync(user);
        var block = WGGuideEditRules.Eligibility(enabled, staff, playtime, minutes, sent, limit);
        var agreed = await _account.LicenseAgreedAsync(userId);
        return new WGGuideEditEligibility(
            block,
            reviewer,
            staff,
            staff ? 0 : WGGuideEditRules.MinutesLeft(playtime, minutes),
            staff ? -1 : Math.Max(0, limit - sent),
            agreed,
            enabled);
    }

    /// <summary>
    /// Stores a suggestion sent from the panel, after the checks one from the game gets: busy, eligibility, licence,
    /// then the page and text rules. <paramref name="baseHash"/> is the panel's hash of the shipped page it started
    /// from; when this server reads its own pages, a different one is refused as stale. Returns the stored number, or
    /// 0 and the Fluent id of why it was refused.
    /// </summary>
    public async Task<(int Id, string? Error)> SuggestFromPanelAsync(Guid userId, string authorName, string page,
        string baseHash, string text, string summary)
    {
        var user = new NetUserId(userId);
        if (!_sending.Add(user))
            return (0, "wg-guidebook-edit-error-busy");

        try
        {
            var eligibility = await EligibilityAsync(userId);
            if (eligibility.Block != WGGuideEditBlock.None)
                return (0, BlockError(eligibility.Block));

            if (eligibility.LicenseAgreed != true)
                return (0, eligibility.LicenseAgreed == null ? "wg-guidebook-edit-error-loading" : "wg-guidebook-edit-error-license");

            if (ShippedHash(page) is { } shipped && shipped != baseHash)
                return (0, "wg-guidebook-edit-error-stale");

            return await StoreSuggestionAsync(userId, authorName, page, text, summary, baseHash);
        }
        finally
        {
            _sending.Remove(user);
        }
    }

    /// <summary>A player's overall playtime as last saved, for one who is offline. None saved is none played.</summary>
    private async Task<TimeSpan> StoredPlaytimeAsync(Guid userId)
    {
        foreach (var time in await _db.GetPlayTimes(userId))
        {
            if (time.Tracker == PlayTimeTrackingShared.TrackerOverall)
                return time.TimeSpent;
        }

        return TimeSpan.Zero;
    }

    /// <summary>
    /// Whether an offline account is an active admin (a stored admin row, neither suspended nor deadminned) and whether
    /// it holds the guidebook flag, by its stored admin rank and flags as the admin manager reads them.
    /// </summary>
    private async Task<(bool Staff, bool Reviewer)> StoredAdminAsync(NetUserId user)
    {
        try
        {
            if (await _db.GetAdminDataForAsync(user) is not { Suspended: false, Deadminned: false } admin)
                return (false, false);

            var flags = AdminFlags.None;
            if (admin.AdminRank?.Flags is { } rankFlags)
                flags = AdminFlagsHelper.NamesToFlags(rankFlags.Select(f => f.Flag));

            if (admin.Flags is { } own)
            {
                foreach (var flag in own)
                {
                    var value = AdminFlagsHelper.NameToFlag(flag.Flag);
                    flags = flag.Negative ? flags & ~value : flags | value;
                }
            }

            return (true, (flags & AdminFlags.Guidebook) != 0);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read the admin flags of {user}: {e}");
            return (false, false);
        }
    }

    private string? ShippedText(string page)
    {
        if (!_proto.TryIndex<GuideEntryPrototype>(page, out var entry) || !_res.TryContentFileRead(entry.Text, out var stream))
            return null;

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private async void OnSubmit(WGGuideEditSubmitEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var user = session.UserId;
        if (!_sending.Add(user))
        {
            Answer(session, ev.Page, 0, "wg-guidebook-edit-error-busy");
            return;
        }

        try
        {
            var staff = _admins.IsAdmin(session);
            var sent = staff ? 0 : await CountTodayAsync(user);
            var block = Block(session, staff, sent);
            if (block != WGGuideEditBlock.None)
            {
                Answer(session, ev.Page, 0, BlockError(block));
                return;
            }

            var loaded = _account.IsLoaded(session);
            if (ev.Agreed && loaded)
                _account.SetLicenseAgreed(session);

            if (!ev.Agreed && !(loaded && _account.LicenseAgreed(session)))
            {
                Answer(session, ev.Page, 0, loaded ? "wg-guidebook-edit-error-license" : "wg-guidebook-edit-error-loading");
                return;
            }

            var (id, error) = await StoreSuggestionAsync(user.UserId, session.Name, ev.Page, ev.Text, ev.Summary, ev.ShippedHash);
            Answer(session, ev.Page, id, error);
        }
        catch (Exception e)
        {
            Log.Error($"Could not store a guidebook edit from {session.Name}: {e}");
            Answer(session, ev.Page, 0, "wg-guidebook-edit-error-failed");
        }
        finally
        {
            _sending.Remove(user);
        }
    }

    private void Answer(ICommonSession session, string page, int id, string? error)
    {
        Send(session, new WGGuideEditResultEvent { Page = page, RevisionId = id, Error = error });
    }

    private Task<int> CountTodayAsync(NetUserId user)
    {
        return _db.CountGuidebookRevisionsSinceAsync(user.UserId, DateTime.UtcNow - WGGuideEditRules.LimitWindow);
    }

    private WGGuideEditBlock Block(ICommonSession session, bool staff, int sent)
    {
        return WGGuideEditRules.Eligibility(
            _cfg.GetCVar(WGGuideEditCVars.Enabled),
            staff,
            Playtime(session),
            _cfg.GetCVar(WGGuideEditCVars.MinPlaytimeMinutes),
            sent,
            _cfg.GetCVar(WGGuideEditCVars.DailyLimit));
    }

    private TimeSpan? Playtime(ICommonSession session)
    {
        return _playTime.TryGetTrackerTime(session, PlayTimeTrackingShared.TrackerOverall, out var time) ? time : null;
    }

    /// <summary>The Fluent id of why a block refuses a suggestion.</summary>
    public static string BlockError(WGGuideEditBlock block)
    {
        return block switch
        {
            WGGuideEditBlock.Disabled => "wg-guidebook-edit-error-disabled",
            WGGuideEditBlock.Playtime => "wg-guidebook-edit-error-playtime",
            WGGuideEditBlock.DailyLimit => "wg-guidebook-edit-error-daily",
            _ => "wg-guidebook-edit-error-loading",
        };
    }

    private async void OnStatusRequest(WGGuideEditStatusRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (Throttled(session, Throttle.Status, StatusInterval))
            return;

        try
        {
            await SendStatusAsync(session);
        }
        catch (Exception e)
        {
            Log.Error($"Could not work out the guidebook edit status of {session.Name}: {e}");
        }
    }

    private async Task SendStatusAsync(ICommonSession session)
    {
        var reviewer = _admins.HasAdminFlag(session, AdminFlags.Guidebook);
        var staff = _admins.IsAdmin(session);
        var sent = staff ? 0 : await CountTodayAsync(session.UserId);
        var minutes = _cfg.GetCVar(WGGuideEditCVars.MinPlaytimeMinutes);
        var status = new WGGuideEditStatusEvent
        {
            Block = Block(session, staff, sent),
            MinutesLeft = staff ? 0 : WGGuideEditRules.MinutesLeft(Playtime(session), minutes),
            Remaining = staff ? -1 : Math.Max(0, _cfg.GetCVar(WGGuideEditCVars.DailyLimit) - sent),
            LicenseAgreed = _account.IsLoaded(session) && _account.LicenseAgreed(session),
            Reviewer = reviewer,
            Pending = reviewer ? _pending : 0,
        };

        if (reviewer && !CanReadShipped)
            status.CheckPages = await CheckPagesAsync();

        Send(session, status);
    }

    private async void OnDraftRequest(WGGuideEditDraftRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (Throttled(session, Throttle.Draft, StatusInterval))
            return;

        try
        {
            var reply = new WGGuideEditDraftEvent { Page = ev.Page };
            var pending = await _db.GetGuidebookRevisionsAsync(WGGuideRevisionStatusIds.Pending, ev.Page, ReviewListLimit);
            var mine = pending.FirstOrDefault(r => r.AuthorUserId == session.UserId.UserId);
            if (mine != null && await _db.GetGuidebookRevisionAsync(mine.Id) is { } full)
            {
                reply.RevisionId = full.Id;
                reply.Text = full.Text;
                reply.Summary = full.Summary;
            }

            Send(session, reply);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read the pending guidebook edit of {session.Name}: {e}");
        }
    }

    #endregion

    #region Contributors

    /// <summary>
    /// Everyone who wrote an approved, merged or superseded edit to a page, earliest first, each once. Kept until the
    /// page's edits change.
    /// </summary>
    public async Task<List<WGGuideRevisionAuthor>> ContributorsAsync(string page)
    {
        if (_contributors.TryGetValue(page, out var kept))
            return kept;

        var superseded = await _db.GetGuidebookRevisionsAsync(WGGuideRevisionStatusIds.Superseded, page, SupersededLimit);
        var credited = await _db.GetGuidebookRevisionAuthorsAsync(page);

        var result = new List<WGGuideRevisionAuthor>();
        var seen = new HashSet<Guid>();
        foreach (var rev in superseded.OrderBy(r => r.Id))
        {
            if (seen.Add(rev.AuthorUserId))
                result.Add(new WGGuideRevisionAuthor(rev.AuthorUserId, rev.AuthorName));
        }

        foreach (var author in credited)
        {
            if (seen.Add(author.UserId))
                result.Add(author);
        }

        _contributors[page] = result;
        return result;
    }

    private async void OnContributorsRequest(WGGuideEditContributorsRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ev.Page.Length == 0 || Throttled(session, Throttle.Contributors, ContributorsInterval))
            return;

        try
        {
            var authors = await ContributorsAsync(ev.Page);
            var reply = new WGGuideEditContributorsEvent
            {
                Page = ev.Page,
                Names = authors.Take(ContributorNames).Select(a => a.Name).ToList(),
                Others = Math.Max(0, authors.Count - ContributorNames),
            };
            Send(session, reply);
        }
        catch (Exception e)
        {
            Log.Error($"Could not read the contributors of guide page {ev.Page}: {e}");
        }
    }

    #endregion

    #region Review

    /// <summary>The pending and stale suggestions, newest first.</summary>
    public async Task<List<WGGuideRevisionSummary>> ReviewListAsync()
    {
        var pending = await _db.GetGuidebookRevisionsAsync(WGGuideRevisionStatusIds.Pending, null, ReviewListLimit);
        var stale = await _db.GetGuidebookRevisionsAsync(WGGuideRevisionStatusIds.Stale, null, ReviewListLimit);
        return pending.Concat(stale).OrderByDescending(r => r.Id).Take(ReviewListLimit).ToList();
    }

    /// <summary>
    /// A suggestion for review. A pending one written against another version of the shipped page is marked stale
    /// first. The shipped hash is this server's own, or <paramref name="clientShippedHash"/> when it can't read pages.
    /// </summary>
    public async Task<WGGuideReviewOpen?> OpenForReviewAsync(int id, string? clientShippedHash = null)
    {
        if (await _db.GetGuidebookRevisionAsync(id) is not { } rev)
            return null;

        var shipped = ShippedHash(rev.Page);
        if (shipped == null && WGGuideTextHash.IsHash(clientShippedHash))
            shipped = clientShippedHash;

        var stale = rev.Status == WGGuideRevisionStatusIds.Stale;
        if (rev.Status == WGGuideRevisionStatusIds.Pending && WGGuideEditRules.PendingIsStale(rev.BaseHash, shipped))
        {
            await SetStatusKeepingReview(rev, WGGuideRevisionStatusIds.Stale);
            rev = rev with { Status = WGGuideRevisionStatusIds.Stale };
            stale = true;
            await RefreshPendingAsync();
        }

        return new WGGuideReviewOpen(rev, shipped, stale);
    }

    /// <summary>
    /// Approves or rejects a suggestion; the one path for the game and the panel. Approving makes it live at once and
    /// supersedes the page's earlier live edit; rejecting a live one stops serving it.
    /// </summary>
    public async Task<WGGuideDecision> DecideAsync(int id, bool approve, Guid? reviewerUserId, string reviewerName, string? note,
        string? clientShippedHash = null)
    {
        if (!_deciding.Add(id))
            return new WGGuideDecision(WGGuideDecideOutcome.Busy, string.Empty, false);

        try
        {
            if (await _db.GetGuidebookRevisionAsync(id) is not { } rev)
                return new WGGuideDecision(WGGuideDecideOutcome.NotFound, string.Empty, false);

            var name = WGGuideEditRules.Clean(reviewerName, WGGuideEditRules.MaxName, false);
            var cleanNote = WGGuideEditRules.Clean(note, WGGuideEditRules.MaxNote, true).Trim();
            var storedNote = cleanNote.Length == 0 ? null : cleanNote;
            var now = DateTime.UtcNow;

            if (!approve)
            {
                if (rev.Status is not (WGGuideRevisionStatusIds.Pending or WGGuideRevisionStatusIds.Stale or WGGuideRevisionStatusIds.Approved))
                    return new WGGuideDecision(WGGuideDecideOutcome.WrongStatus, rev.Status, rev.Live);

                await _db.SetGuidebookRevisionStatusAsync(id, WGGuideRevisionStatusIds.Rejected, reviewerUserId, name, storedNote, now);
                if (rev.Live || LiveRevision(rev.Page) == id)
                    await UnserveAsync(rev.Page, id);

                _contributors.Remove(rev.Page);
                _adminLogs.Add(LogType.AdminCommands, LogImpact.Low,
                    $"{name} rejected guidebook edit #{id} to {rev.Page} by {rev.AuthorName}");
                Tell(rev.AuthorUserId, "wg-guidebook-edit-rejected-notice", rev.Page, storedNote);
                await RefreshPendingAsync();
                return new WGGuideDecision(WGGuideDecideOutcome.Done, WGGuideRevisionStatusIds.Rejected, false);
            }

            if (rev.Status == WGGuideRevisionStatusIds.Stale)
                return new WGGuideDecision(WGGuideDecideOutcome.Stale, rev.Status, rev.Live);

            if (rev.Status != WGGuideRevisionStatusIds.Pending)
                return new WGGuideDecision(WGGuideDecideOutcome.WrongStatus, rev.Status, rev.Live);

            var shipped = ShippedHash(rev.Page);
            if (shipped == null && WGGuideTextHash.IsHash(clientShippedHash))
                shipped = clientShippedHash;

            if (WGGuideEditRules.PendingIsStale(rev.BaseHash, shipped))
            {
                await SetStatusKeepingReview(rev, WGGuideRevisionStatusIds.Stale);
                await RefreshPendingAsync();
                return new WGGuideDecision(WGGuideDecideOutcome.Stale, WGGuideRevisionStatusIds.Stale, false);
            }

            await _db.SetGuidebookRevisionStatusAsync(id, WGGuideRevisionStatusIds.Approved, reviewerUserId, name, storedNote, now);

            if (_live.TryGetValue(rev.Page, out var previous) && previous.Id != id
                && await _db.GetGuidebookRevisionAsync(previous.Id) is { } old)
            {
                await SetStatusKeepingReview(old, WGGuideRevisionStatusIds.Superseded);
            }

            await _db.SetGuidebookRevisionLiveAsync(id, true);
            Serve(rev.Page, new LiveEntry(id, WGGuideRevisionStatusIds.Approved, rev.BaseHash, rev.Text,
                WGGuideTextHash.ContentHash(rev.Text)));

            _contributors.Remove(rev.Page);
            _adminLogs.Add(LogType.AdminCommands, LogImpact.Low,
                $"{name} approved guidebook edit #{id} to {rev.Page} by {rev.AuthorName}");
            Tell(rev.AuthorUserId, "wg-guidebook-edit-approved-notice", rev.Page, storedNote);
            await RefreshPendingAsync();
            return new WGGuideDecision(WGGuideDecideOutcome.Done, WGGuideRevisionStatusIds.Approved, true);
        }
        finally
        {
            _deciding.Remove(id);
        }
    }

    /// <summary>
    /// Marks revisions merged once a pull request with them has merged. A live one whose shipped page now holds it
    /// stops being served. Returns the IDs marked, those not found, and those no longer served.
    /// </summary>
    public async Task<(List<int> Merged, List<int> Missing, List<int> Retired)> MarkMergedAsync(IEnumerable<int> ids)
    {
        var merged = new List<int>();
        var missing = new List<int>();
        var retired = new List<int>();

        foreach (var id in ids.Distinct())
        {
            if (await _db.GetGuidebookRevisionAsync(id) is not { } rev)
            {
                missing.Add(id);
                continue;
            }

            await SetStatusKeepingReview(rev, WGGuideRevisionStatusIds.Merged);
            merged.Add(id);
            _contributors.Remove(rev.Page);

            if (_live.TryGetValue(rev.Page, out var live) && live.Id == id)
            {
                _live[rev.Page] = live with { Status = WGGuideRevisionStatusIds.Merged };
                var check = WGGuideEditRules.CheckLive(WGGuideRevisionStatusIds.Merged, live.BaseHash, live.TextHash,
                    ShippedHash(rev.Page));
                if (check != WGGuideRevisionCheck.Keep)
                {
                    await UnserveAsync(rev.Page, id);
                    retired.Add(id);
                }
            }
        }

        await RefreshPendingAsync();
        return (merged, missing, retired);
    }

    private async void OnReviewListRequest(WGGuideReviewListRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_admins.HasAdminFlag(session, AdminFlags.Guidebook) || Throttled(session, Throttle.List, StatusInterval))
            return;

        try
        {
            var list = await ReviewListAsync();
            var reply = new WGGuideReviewListEvent();
            foreach (var rev in list)
            {
                reply.Entries.Add(new WGGuideReviewEntry
                {
                    Id = rev.Id,
                    Page = rev.Page,
                    Author = rev.AuthorName,
                    Summary = rev.Summary,
                    Status = rev.Status,
                    Created = rev.Created,
                });
            }

            Send(session, reply);
        }
        catch (Exception e)
        {
            Log.Error($"Could not list guidebook edits for {session.Name}: {e}");
        }
    }

    private async void OnReviewOpen(WGGuideReviewOpenRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_admins.HasAdminFlag(session, AdminFlags.Guidebook) || Throttled(session, Throttle.Open, OpenInterval))
            return;

        try
        {
            if (await OpenForReviewAsync(ev.Id, ev.ShippedHash) is not { } open)
                return;

            var rev = open.Revision;
            Send(session, new WGGuideReviewRevisionEvent
            {
                Id = rev.Id,
                Page = rev.Page,
                Author = rev.AuthorName,
                Summary = rev.Summary,
                Status = rev.Status,
                Text = rev.Text,
                Created = rev.Created,
                Stale = open.Stale,
            });
        }
        catch (Exception e)
        {
            Log.Error($"Could not open guidebook edit #{ev.Id} for {session.Name}: {e}");
        }
    }

    private async void OnReviewDecide(WGGuideReviewDecideEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (!_admins.HasAdminFlag(session, AdminFlags.Guidebook))
            return;

        string? error;
        try
        {
            var decision = await DecideAsync(ev.Id, ev.Approve, session.UserId.UserId, session.Name, ev.Note);
            error = decision.Outcome switch
            {
                WGGuideDecideOutcome.Done => null,
                WGGuideDecideOutcome.NotFound => "wg-guidebook-review-error-not-found",
                WGGuideDecideOutcome.Busy => "wg-guidebook-review-error-busy",
                WGGuideDecideOutcome.Stale => "wg-guidebook-review-error-stale",
                _ => "wg-guidebook-review-error-status",
            };
        }
        catch (Exception e)
        {
            Log.Error($"Could not decide guidebook edit #{ev.Id} for {session.Name}: {e}");
            error = "wg-guidebook-review-error-failed";
        }

        Send(session, new WGGuideReviewResultEvent { Id = ev.Id, Approve = ev.Approve, Error = error });
    }

    /// <summary>For a server without the shipped pages: a reviewer's client hashes its copies, and the same checks run on them.</summary>
    private async void OnReviewCheck(WGGuideReviewCheckEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (CanReadShipped
            || !_admins.HasAdminFlag(session, AdminFlags.Guidebook)
            || Throttled(session, Throttle.Check, CheckInterval))
            return;

        try
        {
            var changed = false;
            foreach (var (page, hash) in ev.Hashes)
            {
                if (!WGGuideTextHash.IsHash(hash))
                    continue;

                if (_live.TryGetValue(page, out var live))
                {
                    var check = WGGuideEditRules.CheckLive(live.Status, live.BaseHash, live.TextHash, hash);
                    if (check != WGGuideRevisionCheck.Keep && await _db.GetGuidebookRevisionAsync(live.Id) is { } rev)
                    {
                        if (check == WGGuideRevisionCheck.Stale)
                            await SetStatusKeepingReview(rev, WGGuideRevisionStatusIds.Stale);

                        await UnserveAsync(page, live.Id);
                        changed = true;
                        Log.Info($"Guidebook edit #{live.Id} to {page} {(check == WGGuideRevisionCheck.Stale ? "is stale" : "retired")}, by {session.Name}'s copy of the page.");
                    }
                }

                foreach (var pending in await _db.GetGuidebookRevisionsAsync(WGGuideRevisionStatusIds.Pending, page, ReviewListLimit))
                {
                    if (!WGGuideEditRules.PendingIsStale(pending.BaseHash, hash)
                        || await _db.GetGuidebookRevisionAsync(pending.Id) is not { } rev)
                        continue;

                    await SetStatusKeepingReview(rev, WGGuideRevisionStatusIds.Stale);
                    changed = true;
                }
            }

            if (changed)
                await RefreshPendingAsync();
        }
        catch (Exception e)
        {
            Log.Error($"Could not check guidebook edits against {session.Name}'s pages: {e}");
        }
    }

    /// <summary>The pages with a live or pending revision, for a reviewer's client to hash.</summary>
    private async Task<List<string>> CheckPagesAsync()
    {
        var pages = new HashSet<string>(_live.Keys);
        foreach (var rev in await _db.GetGuidebookRevisionsAsync(WGGuideRevisionStatusIds.Pending, null, ReviewListLimit))
        {
            pages.Add(rev.Page);
        }

        return pages.ToList();
    }

    #endregion

    #region Serving

    private void Serve(string page, LiveEntry entry)
    {
        _live[page] = entry;
        _uploads.Put(PageUploadPath(page), Encoding.UTF8.GetBytes(entry.Text));
        Broadcast(new WGGuideEditPageChangedEvent { Page = page, TextHash = entry.TextHash });
    }

    private async Task UnserveAsync(string page, int id)
    {
        await _db.SetGuidebookRevisionLiveAsync(id, false);
        if (!_live.TryGetValue(page, out var live) || live.Id != id)
            return;

        _live.Remove(page);
        _uploads.Remove(PageUploadPath(page));
        Broadcast(new WGGuideEditPageChangedEvent { Page = page, TextHash = null });
    }

    #endregion

    #region Helpers

    private Task SetStatusKeepingReview(WGGuideRevision rev, string status)
    {
        return _db.SetGuidebookRevisionStatusAsync(rev.Id, status, rev.ReviewerUserId, rev.ReviewerName, rev.ReviewNote,
            rev.Reviewed ?? DateTime.UtcNow);
    }

    /// <summary>Counts what waits for review and tells every online reviewer.</summary>
    private async Task RefreshPendingAsync()
    {
        _pending = (await ReviewListAsync()).Count;
        var count = new WGGuideReviewCountEvent { Pending = _pending };
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame && _admins.HasAdminFlag(session, AdminFlags.Guidebook))
                RaiseNetworkEvent(count, session);
        }
    }

    /// <summary>Tells a suggestion's author, if online, what became of it.</summary>
    private void Tell(Guid author, string locId, string page, string? note)
    {
        if (!_players.TryGetSessionById(new NetUserId(author), out var session) || session.Status != SessionStatus.InGame)
            return;

        var title = _proto.TryIndex<GuideEntryPrototype>(page, out var entry) ? Loc.GetString(entry.Name) : page;
        var message = Loc.GetString(locId, ("page", FormattedMessage.EscapeText(title)));
        if (note != null)
            message = Loc.GetString("wg-guidebook-edit-notice-note", ("message", message), ("note", FormattedMessage.EscapeText(note)));

        _chat.DispatchServerMessage(session, message);
    }

    private void Send(ICommonSession session, EntityEventArgs ev)
    {
        // The player may have left while the database answered.
        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(ev, session);
    }

    private void Broadcast(EntityEventArgs ev)
    {
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame)
                RaiseNetworkEvent(ev, session);
        }
    }

    private bool Throttled(ICommonSession session, Throttle kind, TimeSpan interval)
    {
        var key = (session.UserId, kind);
        var now = _timing.RealTime;
        if (_next.TryGetValue(key, out var next) && next > now)
            return true;

        _next[key] = now + interval;
        return false;
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player.Status == SessionStatus.InGame && _admins.HasAdminFlag(args.Player, AdminFlags.Guidebook))
            RaiseNetworkEvent(new WGGuideReviewCountEvent { Pending = _pending }, args.Player);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<GuideEntryPrototype>())
            return;

        _locks = null;
        _shipped.Clear();
        _canReadShipped = null;
    }

    #endregion
}

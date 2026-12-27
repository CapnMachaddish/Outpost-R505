using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Guidebook;
using Content.Shared._WG.Guidebook.Signals;
using Content.Shared.GameTicking;
using Content.Shared.Guidebook;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Guidebook.Signals;

/// <summary>
/// Takes what guidebook readers send: finished page views, searches that found nothing and page votes. Views and
/// misses add up in memory per UTC day and go to the database every few minutes, at round end and at shutdown; votes
/// are stored at once. With <see cref="WGGuidebookServerCVars.VisitLog"/> on, each counted view is also kept as a visit
/// row with its player and goes in the same write, and visits older than
/// <see cref="WGGuidebookServerCVars.VisitLogDays"/> are deleted once a day.
/// </summary>
public sealed partial class WGGuideSignalsSystem : EntitySystem
{
    /// <summary>Most views a player may have counted in an hour.</summary>
    public const int ViewsPerHour = 300;

    /// <summary>Most visits kept waiting for a write, as when the database is down; older ones are dropped first.</summary>
    public const int MaxQueuedVisits = 20000;

    private static readonly TimeSpan PruneInterval = TimeSpan.FromDays(1);

    /// <summary>Most different missed searches a player may have counted in an hour.</summary>
    public const int TermsPerHour = 20;

    /// <summary>Most vote lookups a player may make in a minute.</summary>
    public const int VoteRequestsPerMinute = 60;

    /// <summary>Most votes a player may cast in a minute.</summary>
    public const int VotesPerMinute = 20;

    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(5);

    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ITaskManager _tasks = default!;

    private readonly WGGuidePageTally _pages = new();
    private readonly WGGuideMissTally _misses = new();
    private readonly WGGuideRateLimiter _viewLimit = new(ViewsPerHour, TimeSpan.FromHours(1));
    private readonly WGGuideRateLimiter _voteRequestLimit = new(VoteRequestsPerMinute, TimeSpan.FromMinutes(1));
    private readonly WGGuideRateLimiter _voteLimit = new(VotesPerMinute, TimeSpan.FromMinutes(1));
    private readonly Dictionary<NetUserId, (TimeSpan Start, HashSet<string> Terms)> _terms = new();
    private readonly HashSet<string> _lore = new();
    private readonly List<WGGuideVisit> _visits = new();
    private TimeSpan _nextFlush;
    private DateTime _nextPrune = DateTime.MinValue;
    private Task? _flushTask;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGuideSignalsBatchEvent>(OnBatch);
        SubscribeNetworkEvent<WGGuideVoteRequestEvent>(OnVoteRequest);
        SubscribeNetworkEvent<WGGuideVoteSubmitEvent>(OnVoteSubmit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Flush());
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        RebuildLore();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        try
        {
            _tasks.BlockWaitOnTask(Task.WhenAny(FlushAsync(), Task.Delay(ShutdownWait)));
        }
        catch (Exception e)
        {
            Log.Error($"Could not write the guidebook totals at shutdown: {e}");
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.RealTime;
        if (now < _nextFlush)
            return;

        _nextFlush = now + TimeSpan.FromSeconds(Math.Max(10, _cfg.GetCVar(WGGuidebookServerCVars.FlushSeconds)));
        _viewLimit.Prune(now);
        _voteRequestLimit.Prune(now);
        _voteLimit.Prune(now);
        PruneTerms(now);
        Flush();
    }

    /// <summary>Whether views of a page count: it is a guide entry and not a lore page.</summary>
    public bool Countable(string page)
    {
        return WGGuideSignalRules.ValidPageId(page) && _proto.HasIndex<GuideEntryPrototype>(page) && !_lore.Contains(page);
    }

    /// <summary>Whether a page takes votes: it counts and is not a rule page.</summary>
    public bool Ratable(string page)
    {
        return Countable(page) && _proto.TryIndex<GuideEntryPrototype>(page, out var entry) && !entry.RuleEntry;
    }

    /// <summary>
    /// Counts the views that are valid and within the player's hourly allowance on the UTC day of
    /// <paramref name="time"/>, and returns how many counted.
    /// </summary>
    public int RecordViews(NetUserId user, IEnumerable<WGGuideView> views, DateTime time)
    {
        var log = _cfg.GetCVar(WGGuidebookServerCVars.VisitLog);
        var counted = 0;
        foreach (var view in views)
        {
            if (counted >= WGGuideSignalRules.MaxViewsPerBatch)
                break;

            // The client builds this list, so any entry may arrive null.
            if (view?.Page is not { } page || !WGGuideSignalRules.ValidViewSeconds(view.Seconds) || !Countable(page))
                continue;

            if (!_viewLimit.TryTake(user, _timing.RealTime))
                break;

            _pages.Add(time, page, user.UserId, view.Seconds);
            if (log)
                QueueVisit(new WGGuideVisit(user.UserId, page, time - TimeSpan.FromSeconds(view.Seconds), view.Seconds));

            counted++;
        }

        return counted;
    }

    /// <summary>Visits waiting for the next write, oldest first.</summary>
    public IReadOnlyList<WGGuideVisit> QueuedVisits => _visits;

    /// <summary>
    /// Deletes visits older than <see cref="WGGuidebookServerCVars.VisitLogDays"/> days before <paramref name="now"/> and
    /// returns how many went. Does nothing when the setting is 0.
    /// </summary>
    public async Task<int> PruneVisitsAsync(DateTime now)
    {
        var days = _cfg.GetCVar(WGGuidebookServerCVars.VisitLogDays);
        if (days <= 0)
            return 0;

        return await _db.PruneGuidebookVisitsAsync(now.AddDays(-days));
    }

    private void QueueVisit(WGGuideVisit visit)
    {
        if (_visits.Count >= MaxQueuedVisits)
            _visits.RemoveAt(0);

        _visits.Add(visit);
    }

    /// <summary>
    /// Counts each missed search once per player per hour, up to <see cref="TermsPerHour"/> different ones, on the UTC day
    /// of <paramref name="time"/>. Returns how many counted.
    /// </summary>
    public int RecordMisses(NetUserId user, IEnumerable<string> terms, DateTime time)
    {
        var now = _timing.RealTime;
        if (!_terms.TryGetValue(user, out var seen) || now >= seen.Start + TimeSpan.FromHours(1))
        {
            seen = (now, new HashSet<string>());
            _terms[user] = seen;
        }

        var counted = 0;
        var read = 0;
        foreach (var raw in terms)
        {
            if (++read > WGGuideSignalRules.MaxTermsPerBatch)
                break;

            if (WGGuideSignalRules.NormalizeTerm(raw) is not { } term
                || seen.Terms.Contains(term)
                || seen.Terms.Count >= TermsPerHour)
                continue;

            seen.Terms.Add(term);
            _misses.Add(time, term);
            counted++;
        }

        return counted;
    }

    /// <summary>Checks a vote and stores it. Returns the Fluent id of why it was refused, or null once it is stored.</summary>
    public async Task<string?> SetVoteAsync(NetUserId user, string page, string hash, bool helpful, string? reason)
    {
        if (!Ratable(page) || !WGGuideSignalRules.ValidHash(hash) || !WGGuideSignalRules.ValidVote(helpful, reason))
            return "wg-guidebook-signals-error-invalid";

        await _db.SetGuidebookRatingAsync(user.UserId, page, hash, helpful, reason);
        return null;
    }

    /// <summary>
    /// Writes what has added up since the last write. A write already running is waited for first. A failed write is
    /// logged and kept for the next one.
    /// </summary>
    public async Task FlushAsync()
    {
        while (_flushTask is { IsCompleted: false } running)
        {
            await running;
        }

        _flushTask = FlushOnce();
        await _flushTask;
    }

    private void Flush()
    {
        if (_flushTask is not { IsCompleted: false })
            _ = FlushAsync();
    }

    private async Task FlushOnce()
    {
        foreach (var (day, deltas) in _pages.Take(DateTime.UtcNow))
        {
            try
            {
                await _db.AddGuidebookPageStatsAsync(day, deltas);
            }
            catch (Exception e)
            {
                Log.Error($"Could not write the guidebook page totals for {day:yyyy-MM-dd}: {e}");
                _pages.Return(day, deltas);
            }
        }

        foreach (var (day, counts) in _misses.Take())
        {
            try
            {
                await _db.AddGuidebookSearchMissesAsync(day, counts);
            }
            catch (Exception e)
            {
                Log.Error($"Could not write the guidebook search misses for {day:yyyy-MM-dd}: {e}");
                _misses.Return(day, counts);
            }
        }

        if (_visits.Count > 0)
        {
            var visits = new List<WGGuideVisit>(_visits);
            _visits.Clear();
            try
            {
                await _db.AddGuidebookVisitsAsync(visits);
            }
            catch (Exception e)
            {
                Log.Error($"Could not write {visits.Count} guidebook visits: {e}");
                // Put them back ahead of any that arrived meanwhile, within the cap.
                _visits.InsertRange(0, visits);
                if (_visits.Count > MaxQueuedVisits)
                    _visits.RemoveRange(0, _visits.Count - MaxQueuedVisits);
            }
        }

        var now = DateTime.UtcNow;
        if (now < _nextPrune)
            return;

        _nextPrune = now + PruneInterval;
        try
        {
            await PruneVisitsAsync(now);
        }
        catch (Exception e)
        {
            Log.Error($"Could not delete old guidebook visits: {e}");
        }
    }

    private void OnBatch(WGGuideSignalsBatchEvent ev, EntitySessionEventArgs args)
    {
        if (!_cfg.GetCVar(WGGuidebookServerCVars.Signals))
            return;

        var user = args.SenderSession.UserId;
        var now = DateTime.UtcNow;
        if (ev.Views != null)
            RecordViews(user, ev.Views, now);
        if (ev.Misses != null)
            RecordMisses(user, ev.Misses, now);
    }

    private async void OnVoteRequest(WGGuideVoteRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ev.Page is not { } page
            || !Ratable(page)
            || !_cfg.GetCVar(WGGuidebookServerCVars.Signals)
            || !_voteRequestLimit.TryTake(session.UserId, _timing.RealTime))
            return;

        try
        {
            var vote = await _db.GetGuidebookRatingAsync(session.UserId.UserId, page);
            Answer(session, new WGGuideVoteStateEvent
            {
                Page = page,
                Hash = vote?.PageHash,
                Helpful = vote?.Helpful ?? false,
                Reason = vote?.Reason,
            });
        }
        catch (Exception e)
        {
            Log.Error($"Could not read the guidebook vote of {session.Name} on {page}: {e}");
        }
    }

    private async void OnVoteSubmit(WGGuideVoteSubmitEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (ev.Page is not { } page || ev.Hash is not { } hash)
            return;

        if (!_cfg.GetCVar(WGGuidebookServerCVars.Signals))
        {
            Answer(session, new WGGuideVoteStateEvent { Page = page, Error = "wg-guidebook-signals-error-disabled" });
            return;
        }

        if (!_voteLimit.TryTake(session.UserId, _timing.RealTime))
        {
            Answer(session, new WGGuideVoteStateEvent { Page = page, Error = "wg-guidebook-signals-error-busy" });
            return;
        }

        try
        {
            var error = await SetVoteAsync(session.UserId, page, hash, ev.Helpful, ev.Reason);
            Answer(session, error == null
                ? new WGGuideVoteStateEvent { Page = page, Hash = hash, Helpful = ev.Helpful, Reason = ev.Reason }
                : new WGGuideVoteStateEvent { Page = page, Error = error });
        }
        catch (Exception e)
        {
            Log.Error($"Could not store the guidebook vote of {session.Name} on {page}: {e}");
            Answer(session, new WGGuideVoteStateEvent { Page = page, Error = "wg-guidebook-signals-error-failed" });
        }
    }

    private void Answer(ICommonSession session, WGGuideVoteStateEvent ev)
    {
        // The player may have left while the database answered.
        if (session.Status == SessionStatus.Disconnected)
            return;

        RaiseNetworkEvent(ev, session);
    }

    private void PruneTerms(TimeSpan now)
    {
        var stale = new List<NetUserId>();
        foreach (var (user, seen) in _terms)
        {
            if (now >= seen.Start + TimeSpan.FromHours(1))
                stale.Add(user);
        }

        foreach (var user in stale)
        {
            _terms.Remove(user);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<GuideEntryPrototype>())
            RebuildLore();
    }

    /// <summary>Lore pages and everything under them belong to the lore book, the way the client's lore book reads them.</summary>
    private void RebuildLore()
    {
        _lore.Clear();
        foreach (var entry in _proto.EnumeratePrototypes<GuideEntryPrototype>())
        {
            if (entry.Lore)
                AddLore(entry.ID);
        }
    }

    private void AddLore(string id)
    {
        if (!_lore.Add(id) || !_proto.TryIndex<GuideEntryPrototype>(id, out var entry))
            return;

        foreach (var child in entry.Children)
        {
            AddLore(child);
        }
    }
}

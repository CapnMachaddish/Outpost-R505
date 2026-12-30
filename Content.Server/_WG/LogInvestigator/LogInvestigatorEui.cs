using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.LogInvestigator;

/// <summary>
/// The log investigator: pages through a round's logs by players, entities, categories, impact, text, round time,
/// position and ship, and builds the encounter, timeline, nearby, deaths and ship reports.
/// </summary>
public sealed partial class LogInvestigatorEui : BaseEui
{
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ILogManager _log = default!;

    private readonly ISawmill _sawmill;
    private readonly LogQuery? _prefill;
    private readonly LogReportKind? _prefillReport;
    private readonly List<string> _prefillNotes;
    private int _prefillId;

    private CancellationTokenSource _roundCancel = new();
    private CancellationTokenSource _searchCancel = new();
    private CancellationTokenSource _reportCancel = new();

    /// <summary>Cancels the live poll for newer logs, apart from searches and reports.</summary>
    private CancellationTokenSource _tailCancel = new();

    /// <summary>The round load in progress, if any; queries and reports wait for it.</summary>
    private Task? _roundLoad;

    /// <summary>The last round load failed, so the round shown isn't the one asked for.</summary>
    private bool _roundLoadFailed;

    /// <summary>The round the failed load asked for, which the refusal names; not the round still shown.</summary>
    private int _failedRoundId;

    private int _roundId;
    private DateTime? _roundStart;
    private List<LogPlayer> _roundPlayers = new();
    private bool _loading = true;

    /// <summary>The current round when the state was last sent, to send it again when a new round starts.</summary>
    private int _sentCurrentRound;

    /// <summary>Who was aboard the filtered grid, worked out with the search's first page for its later ones.</summary>
    private (int Grid, List<Guid> Players)? _gridPlayers;

    private LogInvestigatorEui(LogQuery? prefill, LogReportKind? report, List<string>? notes)
    {
        IoCManager.InjectDependencies(this);
        _sawmill = _log.GetSawmill(AdminLogManager.SawmillId);
        _prefill = prefill;
        _prefillReport = report;
        _prefillNotes = notes ?? new List<string>();
    }

    /// <summary>Opens the investigator for an admin, filled in with the query, if the investigator is on.</summary>
    /// <param name="notes">Why the query is what it is, shown under the players.</param>
    public static bool TryOpen(ICommonSession admin, LogQuery? prefill, LogReportKind? report = null, List<string>? notes = null)
    {
        if (!IoCManager.Resolve<IConfigurationManager>().GetCVar(LogInvestigatorCVars.Investigator))
            return false;

        IoCManager.Resolve<EuiManager>().OpenEui(new LogInvestigatorEui(prefill, report, notes), admin);
        return true;
    }

    /// <summary>Opens the investigator on one player's logs this round.</summary>
    public static bool TryOpenForPlayer(ICommonSession admin, Guid player)
    {
        return TryOpen(admin, new LogQuery { RoundId = CurrentRound(), Players = new[] { player } });
    }

    /// <summary>
    /// Opens the investigator on an entity's logs this round: a player's ghost or body opens that player's whole round,
    /// anything else the logs that name it. Players and entities are both required, so only one of them is set.
    /// </summary>
    public static bool TryOpenForEntity(ICommonSession admin, EntityUid entity)
    {
        var query = new LogQuery { RoundId = CurrentRound() };
        if (PlayerOf(IoCManager.Resolve<IEntityManager>(), entity) is { } player)
            query.Players = new[] { player };
        else
            query.Entities = new[] { (int) entity };

        return TryOpen(admin, query);
    }

    /// <summary>The player an entity belongs to: its session, else its mind's owner, else the owner of a mind visiting it.</summary>
    public static Guid? PlayerOf(IEntityManager entities, EntityUid entity)
    {
        if (entities.TryGetComponent<ActorComponent>(entity, out var actor))
            return actor.PlayerSession.UserId.UserId;

        var mind = entities.GetComponentOrNull<MindContainerComponent>(entity)?.Mind
                   ?? entities.GetComponentOrNull<VisitingMindComponent>(entity)?.MindId;
        if (mind is not { } mindId || !entities.TryGetComponent<MindComponent>(mindId, out var mindComp))
            return null;

        return (mindComp.UserId ?? mindComp.OriginalOwnerUserId)?.UserId;
    }

    private static int CurrentRound()
    {
        return IoCManager.Resolve<IEntityManager>().System<GameTicker>().RoundId;
    }

    public override async void Opened()
    {
        base.Opened();
        _admins.OnPermsChanged += OnPermsChanged;
        _players.PlayerStatusChanged += OnPlayerStatus;

        try
        {
            await (_roundLoad = LoadRound(_prefill is { RoundId: > 0 } prefill ? prefill.RoundId : CurrentRound()));
        }
        catch (OperationCanceledException)
        {
            // Closed, or another round was picked, before the first load finished.
        }
        catch (Exception e)
        {
            _sawmill.Error($"Log investigator failed to open: {e}");
            Fail(LogRequestKind.Round, e);
        }
    }

    public override void Closed()
    {
        base.Closed();
        _admins.OnPermsChanged -= OnPermsChanged;
        _players.PlayerStatusChanged -= OnPlayerStatus;
        foreach (var source in new[] { _roundCancel, _searchCancel, _reportCancel, _tailCancel })
        {
            source.Cancel();
            source.Dispose();
        }
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player == Player && !_admins.HasAdminFlag(Player, AdminFlags.Logs))
            Close();
    }

    /// <summary>A player who joins the current round goes into the picker; a new round updates "Current".</summary>
    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (IsShutDown || _loading)
            return;

        if (CurrentRound() != _sentCurrentRound)
        {
            StateDirty();
            return;
        }

        if (args.NewStatus != SessionStatus.InGame || _roundId != CurrentRound() || _roundPlayers.Any(p => p.Id == args.Session.UserId.UserId))
            return;

        var character = _entities.System<SharedMindSystem>().GetCharacterName(args.Session.UserId);
        _roundPlayers = _roundPlayers.Append(new LogPlayer(args.Session.UserId.UserId, args.Session.Name, character))
            .OrderBy(p => p.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        _sentCurrentRound = CurrentRound();
        return new LogInvestigatorEuiState
        {
            RoundId = _roundId,
            CurrentRound = _sentCurrentRound,
            RoundStart = _roundStart,
            Players = _roundPlayers,
            Loading = _loading,
            Prefill = _prefillId > 0 ? _prefill : null,
            PrefillReport = _prefillReport,
            PrefillId = _prefillId,
            PrefillNotes = _prefillNotes,
        };
    }

    public override async void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (!_admins.HasAdminFlag(Player, AdminFlags.Logs))
            return;

        var kind = msg switch
        {
            LogInvestigatorRoundMsg => LogRequestKind.Round,
            LogInvestigatorQueryMsg { AfterId: not null, Newer: false } => LogRequestKind.More,
            LogInvestigatorReportRequest => LogRequestKind.Report,
            _ => LogRequestKind.Search,
        };

        try
        {
            switch (msg)
            {
                case LogInvestigatorRoundMsg round:
                    await (_roundLoad = LoadRound(round.RoundId));
                    break;
                case LogInvestigatorQueryMsg query:
                    await RunQuery(query);
                    break;
                case LogInvestigatorReportRequest report:
                    await BuildReport(report);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer request of the same kind, which the window waits for instead.
        }
        catch (Exception e)
        {
            _sawmill.Error($"Log investigator request from {Player.Name} failed: {e}");
            // A failed live poll says nothing; the next one tries again.
            if (msg is not LogInvestigatorQueryMsg { Newer: true })
                Fail(kind, e);
        }
    }

    /// <summary>Tells the window a request failed, so it stops waiting and says why.</summary>
    private void Fail(LogRequestKind kind, Exception e)
    {
        if (IsShutDown || Player.Status == SessionStatus.Disconnected)
            return;

        var reason = e is InvalidOperationException ? e.Message : Loc.GetString("wg-log-investigator-failed-generic");
        SendMessage(new LogInvestigatorFailedMsg(kind, reason));
    }

    private static CancellationToken Renew(ref CancellationTokenSource source)
    {
        source.Cancel();
        source.Dispose();
        source = new CancellationTokenSource();
        return source.Token;
    }

    private bool CanSend => !IsShutDown && Player.Status != SessionStatus.Disconnected;

    #region Round

    /// <summary>
    /// Switches to a round. A newer load cancels this one and any search or report of the old round; nothing is
    /// written after close.
    /// </summary>
    private async Task LoadRound(int roundId)
    {
        var cancel = Renew(ref _roundCancel);
        Renew(ref _searchCancel);
        Renew(ref _reportCancel);
        _loading = true;
        StateDirty();

        LogRoundContext round;
        try
        {
            round = await LogRoundContext.LoadAsync(roundId, _adminLogs, _db, _entities, cancel)
                    ?? throw new KeyNotFoundException($"There is no round {roundId}.");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // No round to search: say so instead of leaving the window loading, and refuse queries until one loads.
            // A load already replaced by a newer one changes nothing.
            if (!cancel.IsCancellationRequested && !IsShutDown)
            {
                // The round already shown stays searchable; only a window with no round yet is stuck.
                _roundLoadFailed = _roundId == 0;
                _failedRoundId = roundId;
                _loading = false;
                StateDirty();
                throw new InvalidOperationException(Loc.GetString("wg-log-investigator-failed-round", ("round", roundId)), e);
            }

            // Replaced by a newer load, or the window closed: its failure is nobody's to see.
            throw new OperationCanceledException(cancel);
        }

        cancel.ThrowIfCancellationRequested();
        _roundLoadFailed = false;
        if (IsShutDown)
            return;

        _roundId = roundId;
        _gridPlayers = null;
        _roundStart = round.Start;
        _roundPlayers = round.Players;

        // The prefill goes out with the first loaded state, so the window never searches the plain round first.
        if (_prefill != null && _prefillId == 0)
            ApplyPrefill();

        _loading = false;
        StateDirty();
    }

    /// <summary>Puts the prefill on the loaded round; a ticket's clock times become round time against its start.</summary>
    private void ApplyPrefill()
    {
        _prefill!.RoundId = _roundId;
        if (_roundStart is { } start)
        {
            if (_prefill.FromUtc is { } from)
                _prefill.FromSeconds = Math.Max(0, Math.Floor((from - start).TotalSeconds));
            if (_prefill.ToUtc is { } to)
                _prefill.ToSeconds = Math.Ceiling((to - start).TotalSeconds);
        }

        _prefill.FromUtc = _prefill.ToUtc = null;
        _prefillId++;
    }

    /// <summary>Waits out a round load in progress, so a query or report neither cancels it nor reads the old round.</summary>
    private async Task WaitForRound()
    {
        while (_roundLoad is { IsCompleted: false } loading)
        {
            try
            {
                await loading;
            }
            catch (OperationCanceledException)
            {
                // Replaced by a newer load, which the loop waits for next.
            }
            catch (Exception)
            {
                // Failed; checked below.
            }
        }

        // A failed load leaves the previous round's id and players behind; nothing runs against them.
        if (_roundLoadFailed)
            throw new InvalidOperationException(Loc.GetString("wg-log-investigator-failed-round", ("round", _failedRoundId)));

        if (CurrentRound() != _sentCurrentRound)
            StateDirty();
    }

    #endregion

    #region Searching

    private async Task RunQuery(LogInvestigatorQueryMsg msg)
    {
        if (msg is { Newer: true, AfterId: { } newest })
        {
            await RunNewer(msg.Query, newest, msg.Poll);
            return;
        }

        await WaitForRound();
        var cancel = Renew(ref _searchCancel);
        var query = msg.Query;
        var first = msg.AfterId == null;

        // A Near point is a place in the round it was picked in; in another round it names nobody who was there.
        if (query.Near != null && query.RoundId != _roundId)
        {
            if (CanSend)
                SendMessage(new LogInvestigatorPageMsg(new List<LogRow>(), true, false, 0, note: Loc.GetString("wg-log-investigator-note-other-round")));
            return;
        }

        query.RoundId = _roundId;

        _sawmill.Info($"Log investigator query from {Player.Name}: round {query.RoundId}, {query.Players.Length} players, {query.Entities.Length} entities, {query.Types?.Count.ToString() ?? "all"} types, text \"{query.Text}\"");
        var stopwatch = new Robust.Shared.Timing.Stopwatch();
        stopwatch.Start();

        var notes = new List<string>();
        if (_roundStart == null && (query.FromSeconds != null || query.ToSeconds != null))
            notes.Add(Loc.GetString("wg-log-investigator-note-no-start"));
        if (query.Entities.Distinct().Count() > ServerDbBase.InvestigatorEntityCap)
            notes.Add(Loc.GetString("wg-log-investigator-note-entities", ("count", ServerDbBase.InvestigatorEntityCap)));

        // Near and grid turn into players once, on the first page; later pages and live updates send those players.
        Guid[]? resolved = null;
        if (first && query.Near != null)
        {
            if (!await ApplyNear(query, cancel))
            {
                if (CanSend)
                    SendMessage(new LogInvestigatorPageMsg(new List<LogRow>(), true, false, 0, resolvedPlayers: Array.Empty<Guid>(), note: Loc.GetString("wg-log-investigator-note-nobody-near")));
                return;
            }

            resolved = query.Players;
            query.Near = null;
        }

        var aboard = await GridPlayers(query, first, cancel);
        var page = _cfg.GetCVar(LogInvestigatorCVars.PageSize);
        var (rows, hasMore, total) = await Page(query, msg.AfterId, page, first, false, aboard, cancel);
        cancel.ThrowIfCancellationRequested();

        _sawmill.Info($"Sent {rows.Count} logs to {Player.Name} in {stopwatch.Elapsed.TotalMilliseconds} ms");
        if (CanSend)
            SendMessage(new LogInvestigatorPageMsg(rows, first, hasMore, total, resolvedPlayers: resolved, note: notes.Count > 0 ? string.Join(" ", notes) : null));
    }

    /// <summary>
    /// The logs newer than the top of a newest-first list, so it stays live. It doesn't cancel a search or report in
    /// progress; a newer poll replaces an older one.
    /// </summary>
    private async Task RunNewer(LogQuery query, int newest, int poll)
    {
        if (IsShutDown || _roundLoad is { IsCompleted: false } || _roundLoadFailed || query.RoundId != _roundId || query.Near != null)
            return;

        var cancel = Renew(ref _tailCancel);
        var aboard = await GridPlayers(query, false, cancel);
        var page = _cfg.GetCVar(LogInvestigatorCVars.PageSize);
        var (rows, hasMore, _) = await Page(query, newest, page, false, true, aboard, cancel);
        cancel.ThrowIfCancellationRequested();

        if (rows.Count > 0 && CanSend)
            SendMessage(new LogInvestigatorPageMsg(rows, false, hasMore, null, newer: true, poll: poll));
    }

    /// <summary>
    /// A page of the query. Filters the database can't apply (role, admin, damage, exact prototype) are applied to what
    /// it returns, reading on until the page is full or <see cref="LogReportBuilder.ReportPages"/> pages were read; such pages aren't
    /// counted.
    /// </summary>
    private async Task<(List<LogRow> Rows, bool HasMore, int? Total)> Page(LogQuery query, int? after, int limit, bool count, bool newer,
        List<Guid>? aboard, CancellationToken cancel)
    {
        if (!query.NeedsPostFilter)
            return await _db.GetInvestigatorLogsAsync(query, _roundStart, after, limit, count, cancel, newer, aboard);

        var found = new List<LogRow>();
        var cursor = after;
        var more = false;
        for (var read = 0; read < LogReportBuilder.ReportPages && found.Count < limit; read++)
        {
            var (rows, hasMore, _) = await _db.GetInvestigatorLogsAsync(query, _roundStart, cursor, limit, false, cancel, newer, aboard);
            found.AddRange(rows.Where(r => Passes(query, r)));
            more = hasMore;

            // A live poll reads newest first above the list, so it can't page on; one page of it is enough.
            if (!hasMore || rows.Count == 0 || newer)
                break;
            cursor = rows[^1].Id;
        }

        if (found.Count > limit)
        {
            found.RemoveRange(limit, found.Count - limit);
            more = true;
        }

        return (found, more, null);
    }

    /// <summary>Whether a row passes the filters applied after reading.</summary>
    public static bool Passes(LogQuery query, LogRow row)
    {
        if (query.AdminInvolved && !row.Refs.Any(r => r.Admin))
            return false;

        if (query.MinDamage is { } min && (row.Damage ?? 0) < min)
            return false;

        if (query.Prototype is { } prototype && !row.Refs.Any(r => string.Equals(r.Prototype, prototype.Trim(), StringComparison.OrdinalIgnoreCase)))
            return false;

        if (query.Role != LogRole.Any && query.Players.Length > 0)
        {
            var players = query.Players.ToHashSet();
            if (!row.Refs.Any(r => r.Player is { } p && players.Contains(p) && LogReports.RoleOf(r.Key) == query.Role))
                return false;
        }

        return true;
    }

    /// <summary>
    /// For a grid filter, the players aboard in the window, from position samples: found with a search's first page
    /// and kept for its later pages and live updates.
    /// </summary>
    private async Task<List<Guid>?> GridPlayers(LogQuery query, bool fresh, CancellationToken cancel)
    {
        if (query.Grid is not { } grid)
            return null;

        if (!fresh && _gridPlayers is { } known && known.Grid == grid)
            return known.Players;

        var (from, to) = LogReportBuilder.Window(query, _roundStart, LogReportBuilder.GridLookBack);
        var aboard = (await _db.GetGridPositionsAsync(_roundId, grid, from, to, cancel)).Select(p => p.PlayerUserId).Distinct().ToList();
        _gridPlayers = (grid, aboard);
        return aboard;
    }

    /// <summary>
    /// Narrows a query with a Near point to the players within its radius at the point's moment. False when nobody
    /// was. Asking for logs involving all of the chosen players keeps that: every one of them has to have been there.
    /// </summary>
    private async Task<bool> ApplyNear(LogQuery query, CancellationToken cancel)
    {
        if (query.Near is not { } near)
            return true;

        var positions = await _db.GetPlayerPositionsAsync(_roundId, near.At - LogReportBuilder.NearbyWindow, near.At + LogReportBuilder.NearbyWindow, cancel);
        var radius = Math.Clamp(query.NearRadius, 1, 200);
        var found = LogReports.Nearby(near, radius, positions, new Dictionary<Guid, string>(), new HashSet<Guid>())
            .Select(n => n.Player)
            .ToHashSet();

        if (query.AllPlayers && query.Players.Length > 0)
            return query.Players.All(found.Contains);

        if (query.Players.Length > 0)
            found.IntersectWith(query.Players);

        query.Players = found.ToArray();
        query.AllPlayers = false;
        return found.Count > 0;
    }

    #endregion

    #region Reports

    private async Task BuildReport(LogInvestigatorReportRequest request)
    {
        await WaitForRound();
        var cancel = Renew(ref _reportCancel);
        var query = request.Query;

        // A picked log's place is in the round it was picked in; asked of another round it names unrelated players.
        if ((request.Point != null || query.Near != null) && query.RoundId != _roundId)
            throw new InvalidOperationException(Loc.GetString("wg-log-investigator-note-other-round"));

        var builder = new LogReportBuilder(_db, _entities, _proto, new LogRoundContext(_roundId, _roundStart, _roundPlayers));
        var report = await builder.Build(request.Kind, query, request.Point, request.Radius, cancel);

        if (CanSend)
            SendMessage(new LogInvestigatorReportMsg(report));
    }

    #endregion
}

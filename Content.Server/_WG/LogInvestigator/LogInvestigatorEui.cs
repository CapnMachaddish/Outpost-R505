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
public sealed class LogInvestigatorEui : BaseEui
{
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ILogManager _log = default!;

    /// <summary>The most rows a report reads of each kind.</summary>
    private const int ReportRows = 5000;
    private const int ReportPages = 10;

    /// <summary>The most players one timeline report covers, each in a block of its own.</summary>
    private const int TimelinePlayers = 5;

    /// <summary>The window around a moment that "who was nearby" reads samples from.</summary>
    private static readonly TimeSpan NearbyWindow = TimeSpan.FromSeconds(30);

    /// <summary>The window around a moment that the Nearby report's filter searches.</summary>
    private static readonly TimeSpan NearbyFilterWindow = TimeSpan.FromSeconds(60);

    /// <summary>How far back a ship or grid filter with no window reads who was aboard.</summary>
    private static readonly TimeSpan GridLookBack = TimeSpan.FromMinutes(30);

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

    /// <summary>The report being built read as many rows as it may of some kind, so it may be missing some.</summary>
    /// <summary>
    /// The report being built read as many rows as it may of some kind, so it may be missing some. Async-local, so
    /// each report has its own: one still finishing can't mark the report that replaced it.
    /// </summary>
    private readonly AsyncLocal<ReportCut?> _reportCut = new();

    private sealed class ReportCut
    {
        public bool Cut;
    }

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

        Round round;
        DateTime? began;
        Dictionary<Guid, string> sampledNames;
        try
        {
            round = await _adminLogs.Round(roundId);
            var current = roundId == CurrentRound();

            // The round row's start is the lobby's; the round itself began at its first spawns.
            var ticker = _entities.System<GameTicker>();
            began = current && ticker.RunLevel != GameRunLevel.PreRoundLobby
                ? DateTime.UtcNow - ticker.RoundDuration()
                : await _db.GetRoundBeganAsync(roundId, cancel);
            sampledNames = current ? new Dictionary<Guid, string>() : await _db.GetRoundCharacterNamesAsync(roundId, cancel);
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
        _roundStart = began ?? (round.StartDate is { } start ? DateTime.SpecifyKind(start, DateTimeKind.Utc) : null);

        // Character names come from the minds for players still here, otherwise from the last position sample.
        var minds = _entities.System<SharedMindSystem>();
        var isCurrent = roundId == CurrentRound();
        _roundPlayers = round.Players
            .Select(p => new LogPlayer(p.UserId, p.LastSeenUserName,
                isCurrent ? minds.GetCharacterName(new NetUserId(p.UserId)) : sampledNames.GetValueOrDefault(p.UserId)))
            .OrderBy(p => p.Username, StringComparer.OrdinalIgnoreCase)
            .ToList();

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
    /// it returns, reading on until the page is full or <see cref="ReportPages"/> pages were read; such pages aren't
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
        for (var read = 0; read < ReportPages && found.Count < limit; read++)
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

        var (from, to) = Window(query, GridLookBack);
        var aboard = (await _db.GetGridPositionsAsync(_roundId, grid, from, to, cancel)).Select(p => p.PlayerUserId).Distinct().ToList();
        _gridPlayers = (grid, aboard);
        return aboard;
    }

    /// <summary>The query's window in UTC; with no start, <paramref name="lookBack"/> before its end; with no end, now.</summary>
    private (DateTime From, DateTime To) Window(LogQuery query, TimeSpan lookBack)
    {
        var start = _roundStart ?? DateTime.UtcNow;
        var to = query.ToSeconds is { } toSeconds ? start.AddSeconds(toSeconds) : DateTime.UtcNow;
        var from = query.FromSeconds is { } fromSeconds ? start.AddSeconds(fromSeconds) : to - lookBack;
        return (from, to);
    }

    /// <summary>
    /// Narrows a query with a Near point to the players within its radius at the point's moment. False when nobody
    /// was. Asking for logs involving all of the chosen players keeps that: every one of them has to have been there.
    /// </summary>
    private async Task<bool> ApplyNear(LogQuery query, CancellationToken cancel)
    {
        if (query.Near is not { } near)
            return true;

        var positions = await _db.GetPlayerPositionsAsync(_roundId, near.At - NearbyWindow, near.At + NearbyWindow, cancel);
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

        query.RoundId = _roundId;
        var cut = new ReportCut();
        _reportCut.Value = cut;
        var radius = Math.Clamp(request.Radius, 1, 200);

        var report = request.Kind switch
        {
            LogReportKind.Encounter => await Encounter(query, radius, cancel),
            LogReportKind.Timeline => await Timeline(query, cancel),
            LogReportKind.Nearby when request.Point is { } point => await Nearby(point, radius, cancel),
            LogReportKind.Deaths => await Deaths(query, cancel),
            LogReportKind.Ship => await Ship(query, cancel),
            _ => null,
        };

        cancel.ThrowIfCancellationRequested();
        if (report == null)
            throw new InvalidOperationException(Loc.GetString("wg-log-investigator-failed-report-input"));

        // A report that hit the row cap says so first, so nobody reads a partial fight as the whole of it.
        if (cut.Cut)
        {
            var sections = new List<LogReportSection> { new(Loc.GetString("wg-log-report-cut-title"), new List<string> { Loc.GetString("wg-log-report-cut", ("rows", ReportRows)) }) };
            sections.AddRange(report.Sections);
            report = report with { Sections = sections };
        }

        if (CanSend)
            SendMessage(new LogInvestigatorReportMsg(report));
    }

    private string PlayerName(Guid player)
    {
        return _roundPlayers.FirstOrDefault(p => p.Id == player) is { } known
            ? known.Character != null ? $"{known.Character} ({known.Username})" : known.Username
            : player.ToString();
    }

    /// <summary>What a report read: whose logs, over which window, how many of each kind.</summary>
    private List<string> Covered(LogQuery query, params (string Kind, int Rows)[] read)
    {
        var lines = new List<string>
        {
            Loc.GetString("wg-log-report-covered-players",
                ("players", query.Players.Length == 0 ? Loc.GetString("wg-log-report-covered-everyone") : string.Join(", ", query.Players.Select(PlayerName))),
                ("between", query.AllPlayers && query.Players.Length >= 2)),
            Loc.GetString("wg-log-report-covered-window",
                ("from", query.FromSeconds is { } from ? LogInvestigatorText.RoundTime(TimeSpan.FromSeconds(from)) : Loc.GetString("wg-log-report-covered-start")),
                ("to", query.ToSeconds is { } to ? LogInvestigatorText.RoundTime(TimeSpan.FromSeconds(to)) : Loc.GetString("wg-log-report-covered-now"))),
            Loc.GetString("wg-log-report-covered-read", ("rows", string.Join(", ", read.Select(r => $"{r.Kind} {r.Rows}")))),
        };
        return lines;
    }

    /// <summary>Grid names for the current round's grids that still exist; past rounds' grids are gone.</summary>
    private Dictionary<int, string> GridNames(IEnumerable<int> grids)
    {
        var names = new Dictionary<int, string>();
        if (_roundId != CurrentRound())
            return names;

        foreach (var grid in grids.Distinct())
        {
            var uid = new EntityUid(grid);
            if (_entities.EntityExists(uid) && _entities.HasComponent<Robust.Shared.Map.Components.MapGridComponent>(uid))
                names[grid] = _entities.GetComponent<MetaDataComponent>(uid).EntityName;
        }

        return names;
    }

    private async Task<LogReport> Encounter(LogQuery query, int radius, CancellationToken cancel)
    {
        var data = new LogReports.EncounterData
        {
            Parties = query.Players.ToHashSet(),
            BetweenOnly = query.AllPlayers && query.Players.Length >= 2,
        };

        var combat = await Rows(Narrow(query, LogReports.CombatTypes), cancel);

        // Every ship's gunners in the window, so a turret hit can be credited whoever fired it.
        var guns = Narrow(query, new HashSet<LogType> { LogType.ShipgunFired }, players: false);
        guns.FromSeconds -= LogReports.GunnerWindow.TotalSeconds;
        guns.ToSeconds += LogReports.GunnerWindow.TotalSeconds;
        var gunRows = await Rows(guns, cancel);
        data.Hits = LogReports.Hits(combat, gunRows);
        data.Guns = gunRows;

        // The same hits the report builds its fights from, so the chat and nearby around them match its first strike.
        var involved = LogReports.PlayerHits(data);
        var firstAt = involved.Count > 0 ? involved.Min(h => h.At) : (DateTime?) null;
        var lastAt = involved.Count > 0 ? involved.Max(h => h.At) : (DateTime?) null;

        // State changes run a little past the window, so a death just after the last hit is still read.
        var states = Narrow(query, new HashSet<LogType> { LogType.Damaged });
        states.Text = "state changed";
        if (states.ToSeconds != null)
            states.ToSeconds += LogReports.KillWindow.TotalSeconds;
        data.States = await Rows(states, cancel);

        if (firstAt is { } fromAt && lastAt is { } toAt)
        {
            var from = Seconds(fromAt - LogReports.ChatLookBack);
            var to = Seconds(toAt + LogReports.AfterWindow);

            // What the parties said before, during and after, and hails to or from the grids they were on.
            var said = new LogQuery { RoundId = query.RoundId, Players = query.Players, FromSeconds = from, ToSeconds = to, Types = new HashSet<LogType> { LogType.Chat }, Ascending = true };
            data.Chat.AddRange(await Rows(said, cancel));

            var grids = combat.SelectMany(r => r.Refs)
                .Where(r => r.Grid != null && r.Player is { } p && (data.Parties.Count == 0 || data.Parties.Contains(p)))
                .Select(r => r.Grid!.Value)
                .Concat(gunRows.Where(g => g.Refs.Any(r => r.Key == "user" && r.Player is { } p && (data.Parties.Count == 0 || data.Parties.Contains(p))))
                    .SelectMany(g => g.Refs.Where(r => r.Key == "entity").Select(r => r.Id)))
                .ToHashSet();
            if (grids.Count > 0)
            {
                var hails = new LogQuery { RoundId = query.RoundId, FromSeconds = from, ToSeconds = to, Types = new HashSet<LogType> { LogType.Chat }, Text = "Hail from", Ascending = true };
                data.Chat.AddRange(await Matching(hails, r => r.Refs.Any(x => x.Key.StartsWith("grid") && grids.Contains(x.Id)), cancel));

                // Hits by no player on the structure of the parties' ships.
                var hull = Narrow(query, LogReports.CombatTypes, players: false);
                hull.IncludeNonPlayers = true;
                var hullRows = await Matching(hull, r => r.Refs.Any(x => LogReports.RoleOf(x.Key) == LogRole.Victim && x.Player == null && x.Grid is { } g && grids.Contains(g)), cancel);
                data.HullHits = LogReports.Hits(hullRows, gunRows).Where(h => h.VictimPlayer == null && h.VictimRef.Grid is { } g && grids.Contains(g)).ToList();
                data.GridNames = GridNames(grids);
            }

            data.Chat = data.Chat.DistinctBy(r => r.Id).ToList();

            // What the dead did next: ghosting or giving up, in the minutes after.
            var deaths = data.States.Select(LogReports.ParseState).OfType<LogReports.StateChange>().Where(s => s.State == "Dead").ToList();
            if (deaths.Count > 0)
            {
                var mind = new LogQuery
                {
                    RoundId = query.RoundId,
                    Players = deaths.Where(d => d.Player != null).Select(d => d.Player!.Value).Distinct().ToArray(),
                    FromSeconds = Seconds(deaths.Min(d => d.At)),
                    ToSeconds = Seconds(deaths.Max(d => d.At) + LogReports.AfterWindow),
                    Types = new HashSet<LogType> { LogType.Mind },
                    Ascending = true,
                };
                if (mind.Players.Length > 0)
                    data.Mind = await Rows(mind, cancel);
            }

            if (involved.MinBy(h => h.At)?.VictimRef is { Map: { } map, X: { } x, Y: { } y } victim)
                data.Nearby = await NearbyList(new LogPoint(map, victim.Grid, x, y, fromAt), radius, cancel);
        }

        data.Covered = Covered(query,
            (Loc.GetString("wg-log-report-kind-combat"), combat.Count),
            (Loc.GetString("wg-log-report-kind-guns"), gunRows.Count),
            (Loc.GetString("wg-log-report-kind-states"), data.States.Count),
            (Loc.GetString("wg-log-report-kind-chat"), data.Chat.Count));
        return LogReports.Encounter(data, _roundStart);
    }

    private async Task<LogReport> Timeline(LogQuery query, CancellationToken cancel)
    {
        if (query.Players.Length == 0)
            throw new InvalidOperationException(Loc.GetString("wg-log-report-pick-player"));

        var categories = new Dictionary<LogType, string>();
        foreach (var category in _proto.EnumeratePrototypes<WGLogCategoryPrototype>())
        {
            foreach (var type in category.Types)
            {
                categories[type] = Loc.GetString(category.Name);
            }
        }

        var sections = new List<LogReportSection>();
        var players = query.Players.Take(TimelinePlayers).ToList();
        var names = players.Select(PlayerName).ToList();

        // Two players read best together: one timeline of both, marking the logs that name both.
        if (players.Count == 2)
        {
            var together = One(query, players.ToArray());
            var rows = await TimelineRows(together, cancel);
            var merged = LogReports.Timeline(string.Join(" & ", names), rows, categories, _roundStart, together, (players[0], players[1]));
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-timeline-together", ("players", string.Join(" & ", names))), new List<string>()));
            sections.AddRange(merged.Sections);
        }

        for (var i = 0; i < players.Count; i++)
        {
            var one = One(query, new[] { players[i] });
            var rows = await TimelineRows(one, cancel);
            var track = rows.Count == 0
                ? new List<WolfgatePlayerPosition>()
                : await _db.GetPlayerTrackAsync(_roundId, players[i], rows.Min(r => r.Date) - LogReports.SampleReach, rows.Max(r => r.Date) + LogReports.SampleReach, cancel);
            var gridNames = GridNames(track.Where(p => p.GridId != null).Select(p => p.GridId!.Value));
            var timeline = LogReports.Timeline(names[i], rows, categories, _roundStart, one, track: track, gridNames: gridNames);
            if (players.Count > 1)
                sections.Add(new LogReportSection(Loc.GetString("wg-log-report-timeline-player", ("player", names[i])), new List<string>()));
            sections.AddRange(timeline.Sections);
        }

        if (query.Players.Length > players.Count)
        {
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-timeline-more-title"),
                new List<string> { Loc.GetString("wg-log-report-timeline-more", ("count", query.Players.Length - players.Count)) }));
        }

        return new LogReport(LogReportKind.Timeline, Loc.GetString("wg-log-report-timeline-title", ("player", string.Join(", ", names))), sections);
    }

    private static LogQuery One(LogQuery query, Guid[] players)
    {
        return new LogQuery
        {
            RoundId = query.RoundId,
            Players = players,
            FromSeconds = query.FromSeconds,
            ToSeconds = query.ToSeconds,
            Types = query.Types,
            Ascending = true,
        };
    }

    /// <summary>
    /// A timeline's logs, oldest first. With no window in a long round they are the newest ones, since a ticket is
    /// about what just happened; the window picks any other stretch.
    /// </summary>
    private async Task<List<LogRow>> TimelineRows(LogQuery query, CancellationToken cancel)
    {
        if (query.FromSeconds != null)
            return await Rows(query, cancel);

        var newest = query.Clone();
        newest.Ascending = false;
        var rows = await Rows(newest, cancel);
        rows.Reverse();
        return rows;
    }

    private async Task<LogReport> Nearby(LogPoint point, int radius, CancellationToken cancel)
    {
        var nearby = await NearbyList(point, radius, cancel);
        var filter = new LogQuery
        {
            RoundId = _roundId,
            Players = nearby.Select(n => n.Player).ToArray(),
            FromSeconds = Seconds(point.At - NearbyFilterWindow),
            ToSeconds = Seconds(point.At + NearbyFilterWindow),
        };
        return LogReports.NearbyReport(point, radius, nearby, _roundStart) with { Filter = nearby.Count > 0 ? filter : null };
    }

    private async Task<List<LogReports.LogPlayerNearby>> NearbyList(LogPoint point, int radius, CancellationToken cancel)
    {
        var from = point.At - NearbyWindow;
        var to = point.At + NearbyWindow;
        var positions = await _db.GetPlayerPositionsAsync(_roundId, from, to, cancel);

        var spokeQuery = new LogQuery { RoundId = _roundId, FromSeconds = Seconds(point.At - NearbyFilterWindow), ToSeconds = Seconds(point.At + NearbyFilterWindow), Types = new HashSet<LogType> { LogType.Chat }, Ascending = true };
        var spoke = (await Rows(spokeQuery, cancel))
            .SelectMany(r => r.Refs)
            .Where(r => r.Player != null)
            .Select(r => r.Player!.Value)
            .ToHashSet();

        var names = _roundPlayers.ToDictionary(p => p.Id, p => p.Username);
        return LogReports.Nearby(point, radius, positions, names, spoke);
    }

    /// <summary>The chosen player's deaths, the hits before each and what they did after.</summary>
    private async Task<LogReport> Deaths(LogQuery query, CancellationToken cancel)
    {
        if (query.Players.Length == 0)
            throw new InvalidOperationException(Loc.GetString("wg-log-report-pick-player"));

        var player = query.Players[0];
        var one = One(query, new[] { player });
        var states = Narrow(one, new HashSet<LogType> { LogType.Damaged });
        states.Text = "to Dead";
        var stateRows = await Rows(states, cancel);

        var combat = await Rows(Narrow(one, LogReports.CombatTypes), cancel);
        var guns = Narrow(one, new HashSet<LogType> { LogType.ShipgunFired }, players: false);
        var hits = LogReports.Hits(combat, await Rows(guns, cancel));

        var after = Narrow(one, new HashSet<LogType> { LogType.Mind, LogType.Chat });
        var afterRows = await Rows(after, cancel);
        return LogReports.Deaths(PlayerName(player), stateRows, hits, afterRows, _roundStart);
    }

    /// <summary>A ship's history: shipyard logs, who was aboard, its gunners and what hit it.</summary>
    private async Task<LogReport> Ship(LogQuery query, CancellationToken cancel)
    {
        if (query.Grid is not { } grid)
            throw new InvalidOperationException(Loc.GetString("wg-log-report-pick-ship"));

        var data = new LogReports.ShipData { Names = _roundPlayers.ToDictionary(p => p.Id, p => p.Username) };
        var named = new LogQuery { RoundId = _roundId, Entities = new[] { grid }, IncludeNonPlayers = true, Ascending = true, FromSeconds = query.FromSeconds, ToSeconds = query.ToSeconds };

        var yard = named.Clone();
        yard.Types = new HashSet<LogType> { LogType.ShipYardUsage };
        data.Yard = await Rows(yard, cancel);

        var guns = named.Clone();
        guns.Types = new HashSet<LogType> { LogType.ShipgunFired };
        data.Guns = await Rows(guns, cancel);

        var (from, to) = Window(query, _roundStart is { } start ? DateTime.UtcNow - start : GridLookBack);
        data.Aboard = await _db.GetGridPositionsAsync(_roundId, grid, from, to, cancel);

        var combat = new LogQuery { RoundId = _roundId, Types = LogReports.CombatTypes, IncludeNonPlayers = true, Ascending = true, FromSeconds = query.FromSeconds, ToSeconds = query.ToSeconds };
        var hullRows = await Matching(combat, r => r.Refs.Any(x => LogReports.RoleOf(x.Key) == LogRole.Victim && x.Player == null && x.Grid == grid), cancel);
        data.HullHits = LogReports.Hits(hullRows, data.Guns).Where(h => h.VictimPlayer == null).ToList();

        data.Name = GridNames(new[] { grid }).GetValueOrDefault(grid)
                    ?? data.Guns.SelectMany(g => g.Refs).FirstOrDefault(r => r.Id == grid)?.Name
                    ?? Loc.GetString("wg-log-report-grid", ("id", grid));
        return LogReports.Ship(data, _roundStart);
    }

    /// <summary>The query limited to these types, oldest first; without players when <paramref name="players"/> is false.</summary>
    private static LogQuery Narrow(LogQuery query, HashSet<LogType> types, bool players = true)
    {
        return new LogQuery
        {
            RoundId = query.RoundId,
            FromSeconds = query.FromSeconds,
            ToSeconds = query.ToSeconds,
            Players = players ? query.Players : Array.Empty<Guid>(),
            Entities = players ? query.Entities : Array.Empty<int>(),
            Types = types,
            Ascending = true,
        };
    }

    /// <summary>Up to <see cref="ReportRows"/> logs for a report; hitting the cap marks the report as cut short.</summary>
    private async Task<List<LogRow>> Rows(LogQuery query, CancellationToken cancel)
    {
        var (rows, more, _) = await _db.GetInvestigatorLogsAsync(query, _roundStart, null, ReportRows, false, cancel);
        if (more && _reportCut.Value is { } cut)
            cut.Cut = true;

        return rows;
    }

    /// <summary>
    /// Rows of the query that pass a filter the database can't apply, paged so the filter sees past the first page.
    /// Stops at <see cref="ReportRows"/> matches or <see cref="ReportPages"/> pages.
    /// </summary>
    private async Task<List<LogRow>> Matching(LogQuery query, Func<LogRow, bool> filter, CancellationToken cancel)
    {
        var found = new List<LogRow>();
        int? after = null;
        var exhausted = false;
        for (var page = 0; page < ReportPages && found.Count < ReportRows; page++)
        {
            var (rows, hasMore, _) = await _db.GetInvestigatorLogsAsync(query, _roundStart, after, ReportRows, false, cancel);
            found.AddRange(rows.Where(filter));
            if (!hasMore || rows.Count == 0)
            {
                exhausted = true;
                break;
            }

            after = rows[^1].Id;
        }

        // Complete only when every candidate was read and every match fits; stopping at the page or match limit with
        // candidates left, or dropping matches past the limit, cuts the report short.
        if ((!exhausted || found.Count > ReportRows) && _reportCut.Value is { } cut)
            cut.Cut = true;

        return found.Take(ReportRows).ToList();
    }

    #endregion

    /// <summary>Seconds since the round started, or null when the start isn't known.</summary>
    private double? Seconds(DateTime at)
    {
        return _roundStart is { } start ? (at - start).TotalSeconds : null;
    }
}

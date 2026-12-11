using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Database;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.LogInvestigator;

/// <summary>A report was asked for without something it needs, such as a player; the message says what.</summary>
public sealed class LogReportInputException(string message) : InvalidOperationException(message);

/// <summary>
/// Builds one of a round's scripted reports from the database, for the investigator window and the Symphony
/// endpoint alike. One builder builds one report, starting on the main thread.
/// </summary>
public sealed class LogReportBuilder(IServerDbManager db, IEntityManager entities, IPrototypeManager proto, LogRoundContext round)
{
    private readonly IServerDbManager _db = db;
    private readonly IEntityManager _entities = entities;
    private readonly IPrototypeManager _proto = proto;
    private readonly LogRoundContext _round = round;

    /// <summary>The most rows a report reads of each kind.</summary>
    public const int ReportRows = 5000;
    public const int ReportPages = 10;

    /// <summary>The most players one timeline report covers, each in a block of its own.</summary>
    public const int TimelinePlayers = 5;

    /// <summary>The window around a moment that "who was nearby" reads samples from.</summary>
    public static readonly TimeSpan NearbyWindow = TimeSpan.FromSeconds(30);

    /// <summary>The window around a moment that the Nearby report's filter searches.</summary>
    public static readonly TimeSpan NearbyFilterWindow = TimeSpan.FromSeconds(60);

    /// <summary>How far back a ship or grid filter with no window reads who was aboard.</summary>
    public static readonly TimeSpan GridLookBack = TimeSpan.FromMinutes(30);

    /// <summary>The report read as many rows as it may of some kind, so it may be missing some.</summary>
    private bool _cut;

    /// <summary>
    /// Builds the report on the builder's round; the radius is kept within 1 to 200. Throws
    /// <see cref="LogReportInputException"/> when the kind lacks its player, ship or point.
    /// </summary>
    public async Task<LogReport> Build(LogReportKind kind, LogQuery query, LogPoint? point, int radius, CancellationToken cancel)
    {
        query.RoundId = _round.RoundId;
        radius = Math.Clamp(radius, 1, 200);

        var report = kind switch
        {
            LogReportKind.Encounter => await Encounter(query, radius, cancel),
            LogReportKind.Timeline => await Timeline(query, cancel),
            LogReportKind.Nearby when point is { } at => await Nearby(at, radius, cancel),
            LogReportKind.Deaths => await Deaths(query, cancel),
            LogReportKind.Ship => await Ship(query, cancel),
            _ => null,
        };

        cancel.ThrowIfCancellationRequested();
        if (report == null)
            throw new LogReportInputException(Loc.GetString("wg-log-investigator-failed-report-input"));

        // A report that hit the row cap says so first, so nobody reads a partial fight as the whole of it.
        if (_cut)
        {
            var sections = new List<LogReportSection> { new(Loc.GetString("wg-log-report-cut-title"), new List<string> { Loc.GetString("wg-log-report-cut", ("rows", ReportRows)) }) };
            sections.AddRange(report.Sections);
            report = report with { Sections = sections };
        }

        return report;
    }

    private int CurrentRound()
    {
        return _entities.System<GameTicker>().RoundId;
    }


    /// <summary>The query's window in UTC; with no start, <paramref name="lookBack"/> before its end; with no end, now.</summary>
    public static (DateTime From, DateTime To) Window(LogQuery query, DateTime? roundStart, TimeSpan lookBack)
    {
        var start = roundStart ?? DateTime.UtcNow;
        var to = query.ToSeconds is { } toSeconds ? start.AddSeconds(toSeconds) : DateTime.UtcNow;
        var from = query.FromSeconds is { } fromSeconds ? start.AddSeconds(fromSeconds) : to - lookBack;
        return (from, to);
    }

    private string PlayerName(Guid player)
    {
        return _round.Players.FirstOrDefault(p => p.Id == player) is { } known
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
        if (_round.RoundId != CurrentRound())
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
        return LogReports.Encounter(data, _round.Start);
    }

    private async Task<LogReport> Timeline(LogQuery query, CancellationToken cancel)
    {
        if (query.Players.Length == 0)
            throw new LogReportInputException(Loc.GetString("wg-log-report-pick-player"));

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
            var merged = LogReports.Timeline(string.Join(" & ", names), rows, categories, _round.Start, together, (players[0], players[1]));
            sections.Add(new LogReportSection(Loc.GetString("wg-log-report-timeline-together", ("players", string.Join(" & ", names))), new List<string>()));
            sections.AddRange(merged.Sections);
        }

        for (var i = 0; i < players.Count; i++)
        {
            var one = One(query, new[] { players[i] });
            var rows = await TimelineRows(one, cancel);
            var track = rows.Count == 0
                ? new List<WolfgatePlayerPosition>()
                : await _db.GetPlayerTrackAsync(_round.RoundId, players[i], rows.Min(r => r.Date) - LogReports.SampleReach, rows.Max(r => r.Date) + LogReports.SampleReach, cancel);
            var gridNames = GridNames(track.Where(p => p.GridId != null).Select(p => p.GridId!.Value));
            var timeline = LogReports.Timeline(names[i], rows, categories, _round.Start, one, track: track, gridNames: gridNames);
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
            RoundId = _round.RoundId,
            Players = nearby.Select(n => n.Player).ToArray(),
            FromSeconds = Seconds(point.At - NearbyFilterWindow),
            ToSeconds = Seconds(point.At + NearbyFilterWindow),
        };
        return LogReports.NearbyReport(point, radius, nearby, _round.Start) with { Filter = nearby.Count > 0 ? filter : null };
    }

    private async Task<List<LogReports.LogPlayerNearby>> NearbyList(LogPoint point, int radius, CancellationToken cancel)
    {
        var from = point.At - NearbyWindow;
        var to = point.At + NearbyWindow;
        var positions = await _db.GetPlayerPositionsAsync(_round.RoundId, from, to, cancel);

        var spokeQuery = new LogQuery { RoundId = _round.RoundId, FromSeconds = Seconds(point.At - NearbyFilterWindow), ToSeconds = Seconds(point.At + NearbyFilterWindow), Types = new HashSet<LogType> { LogType.Chat }, Ascending = true };
        var spoke = (await Rows(spokeQuery, cancel))
            .SelectMany(r => r.Refs)
            .Where(r => r.Player != null)
            .Select(r => r.Player!.Value)
            .ToHashSet();

        var names = _round.Players.ToDictionary(p => p.Id, p => p.Username);
        return LogReports.Nearby(point, radius, positions, names, spoke);
    }

    /// <summary>The chosen player's deaths, the hits before each and what they did after.</summary>
    private async Task<LogReport> Deaths(LogQuery query, CancellationToken cancel)
    {
        if (query.Players.Length == 0)
            throw new LogReportInputException(Loc.GetString("wg-log-report-pick-player"));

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
        return LogReports.Deaths(PlayerName(player), stateRows, hits, afterRows, _round.Start);
    }

    /// <summary>A ship's history: shipyard logs, who was aboard, its gunners and what hit it.</summary>
    private async Task<LogReport> Ship(LogQuery query, CancellationToken cancel)
    {
        if (query.Grid is not { } grid)
            throw new LogReportInputException(Loc.GetString("wg-log-report-pick-ship"));

        var data = new LogReports.ShipData { Names = _round.Players.ToDictionary(p => p.Id, p => p.Username) };
        var named = new LogQuery { RoundId = _round.RoundId, Entities = new[] { grid }, IncludeNonPlayers = true, Ascending = true, FromSeconds = query.FromSeconds, ToSeconds = query.ToSeconds };

        var yard = named.Clone();
        yard.Types = new HashSet<LogType> { LogType.ShipYardUsage };
        data.Yard = await Rows(yard, cancel);

        var guns = named.Clone();
        guns.Types = new HashSet<LogType> { LogType.ShipgunFired };
        data.Guns = await Rows(guns, cancel);

        var (from, to) = Window(query, _round.Start, _round.Start is { } start ? DateTime.UtcNow - start : GridLookBack);
        data.Aboard = await _db.GetGridPositionsAsync(_round.RoundId, grid, from, to, cancel);

        var combat = new LogQuery { RoundId = _round.RoundId, Types = LogReports.CombatTypes, IncludeNonPlayers = true, Ascending = true, FromSeconds = query.FromSeconds, ToSeconds = query.ToSeconds };
        var hullRows = await Matching(combat, r => r.Refs.Any(x => LogReports.RoleOf(x.Key) == LogRole.Victim && x.Player == null && x.Grid == grid), cancel);
        data.HullHits = LogReports.Hits(hullRows, data.Guns).Where(h => h.VictimPlayer == null).ToList();

        data.Name = GridNames(new[] { grid }).GetValueOrDefault(grid)
                    ?? data.Guns.SelectMany(g => g.Refs).FirstOrDefault(r => r.Id == grid)?.Name
                    ?? Loc.GetString("wg-log-report-grid", ("id", grid));
        return LogReports.Ship(data, _round.Start);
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
        var (rows, more, _) = await _db.GetInvestigatorLogsAsync(query, _round.Start, null, ReportRows, false, cancel);
        if (more)
            _cut = true;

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
            var (rows, hasMore, _) = await _db.GetInvestigatorLogsAsync(query, _round.Start, after, ReportRows, false, cancel);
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
        if (!exhausted || found.Count > ReportRows)
            _cut = true;

        return found.Take(ReportRows).ToList();
    }

    /// <summary>Seconds since the round started, or null when the start isn't known.</summary>
    private double? Seconds(DateTime at)
    {
        return _round.Start is { } start ? (at - start).TotalSeconds : null;
    }
}

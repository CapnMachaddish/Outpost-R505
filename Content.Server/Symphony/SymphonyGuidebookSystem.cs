using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Web;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Signals;
using Content.Server.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.Symphony;

/// <summary>
/// What the SSymphony panel reads about the guidebook: daily reading totals per page, the visit log, page votes per
/// version of the text, the searches that found nothing and the page report queue, which it also decides on. Behind
/// the admin API token; every path is a GET except the report decision, a POST.
/// </summary>
public sealed partial class SymphonyGuidebookSystem : EntitySystem
{
    /// <summary>GET daily page totals: ?from=YYYY-MM-DD&amp;to=YYYY-MM-DD&amp;page=EntryId (page optional).</summary>
    public const string StatsPath = "/symphony/guidebook/stats";

    /// <summary>GET one player's visits, newest first: ?player=Guid&amp;before=ISO time&amp;limit=N.</summary>
    public const string VisitsPath = "/symphony/guidebook/visits";

    /// <summary>GET who opened a page: ?page=EntryId&amp;from=YYYY-MM-DD&amp;to=YYYY-MM-DD&amp;limit=N.</summary>
    public const string VisitorsPath = "/symphony/guidebook/visitors";

    /// <summary>GET page reports, newest first: ?status=open&amp;page=EntryId&amp;before=Id&amp;limit=N.</summary>
    public const string ReportsPath = "/symphony/guidebook/reports";

    /// <summary>POST a report's status and reply: {"id", "status", "reply", "staff", "staff_user_id"}.</summary>
    public const string DecidePath = "/symphony/guidebook/reports/decide";

    public const int DefaultVisitLimit = 100;
    public const int MaxVisitLimit = 1000;
    public const int DefaultVisitorLimit = 500;
    public const int MaxVisitorLimit = 5000;
    public const int DefaultReportLimit = 50;
    public const int MaxReportLimit = 500;

    /// <summary>GET vote totals per page and text hash: ?page=EntryId (optional).</summary>
    public const string RatingsPath = "/symphony/guidebook/ratings";

    /// <summary>GET the most made searches that found nothing: ?from=YYYY-MM-DD&amp;to=YYYY-MM-DD&amp;limit=N.</summary>
    public const string MissesPath = "/symphony/guidebook/misses";

    /// <summary>Days a range covers when the panel gives none.</summary>
    public const int DefaultDays = 30;

    /// <summary>The longest range answered, in days.</summary>
    public const int MaxDays = 366;

    public const int DefaultMissLimit = 50;
    public const int MaxMissLimit = 500;

    private const string DayFormat = "yyyy-MM-dd";

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGGuideReportSystem _reports = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the database calls start on the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path != StatsPath && path != RatingsPath && path != MissesPath
            && path != VisitsPath && path != VisitorsPath && path != ReportsPath && path != DecidePath)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;
        if (context.RequestMethod != (path == DecidePath ? HttpMethod.Post : HttpMethod.Get))
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        try
        {
            var query = HttpUtility.ParseQueryString(context.Url.Query);
            if (path == StatsPath)
                await RespondStats(context, query["from"], query["to"], query["page"]);
            else if (path == RatingsPath)
                await RespondRatings(context, query["page"]);
            else if (path == MissesPath)
                await RespondMisses(context, query["from"], query["to"], query["limit"]);
            else if (path == VisitsPath)
                await RespondVisits(context, query["player"], query["before"], query["limit"]);
            else if (path == VisitorsPath)
                await RespondVisitors(context, query["page"], query["from"], query["to"], query["limit"]);
            else if (path == ReportsPath)
                await RespondReports(context, query["status"], query["page"], query["before"], query["limit"]);
            else
                await RespondDecide(context);
        }
        catch (Exception e)
        {
            Log.Error($"Guidebook endpoint {path} failed: {e}");
            await context.RespondErrorAsync(HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task RespondStats(IStatusHandlerContext context, string? fromText, string? toText, string? page)
    {
        if (!TryReadRange(fromText, toText, out var from, out var to, out var problem))
        {
            await Refuse(context, problem);
            return;
        }

        page = string.IsNullOrWhiteSpace(page) ? null : page.Trim();
        var rows = await await _tasks.OnMainThread(() => _db.GetGuidebookPageStatsAsync(from, to, page));
        var days = new JsonArray();
        foreach (var row in rows)
        {
            days.Add(new JsonObject
            {
                ["day"] = row.Day.ToString(DayFormat, CultureInfo.InvariantCulture),
                ["page"] = row.Page,
                ["views"] = row.Views,
                ["unique_players"] = row.UniquePlayers,
                ["seconds"] = row.Seconds,
            });
        }

        var readers = await await _tasks.OnMainThread(() => _db.GetGuidebookReadersAsync(from, to, page));
        var readerList = new JsonArray();
        foreach (var reader in readers)
        {
            readerList.Add(new JsonObject { ["page"] = reader.Page, ["readers"] = reader.Readers });
        }

        var open = await await _tasks.OnMainThread(() => _db.GetGuidebookOpenReportCountsAsync(page));
        var openReports = new JsonObject();
        foreach (var (openPage, count) in open.OrderBy(o => o.Key, StringComparer.Ordinal))
        {
            openReports[openPage] = count;
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["from"] = from.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["to"] = to.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["page"] = page,
            ["days"] = days,
            ["readers"] = readerList,
            ["open_reports"] = openReports,
        });
    }

    private async Task RespondVisits(IStatusHandlerContext context, string? playerText, string? beforeText, string? limitText)
    {
        if (!Guid.TryParse(playerText, out var player))
        {
            await Refuse(context, "player is a user id.");
            return;
        }

        DateTime? before = null;
        if (!string.IsNullOrEmpty(beforeText))
        {
            if (!TryReadTime(beforeText, out var time))
            {
                await Refuse(context, "before is a time written as ISO 8601, such as 2026-12-19T10:00:00Z.");
                return;
            }

            before = time;
        }

        if (!TryReadLimit(limitText, DefaultVisitLimit, MaxVisitLimit, out var limit))
        {
            await Refuse(context, $"limit is a whole number from 1 to {MaxVisitLimit}.");
            return;
        }

        var visits = await await _tasks.OnMainThread(() => _db.GetGuidebookPlayerVisitsAsync(player, before, limit));
        var names = await Names(new List<Guid> { player });
        var list = new JsonArray();
        foreach (var visit in visits)
        {
            list.Add(new JsonObject
            {
                ["page"] = visit.Page,
                ["opened"] = IsoTime(visit.Opened),
                ["seconds"] = visit.Seconds,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["player"] = player.ToString(),
            ["name"] = names.GetValueOrDefault(player),
            ["visits"] = list,
            ["next_before"] = visits.Count == limit ? IsoTime(visits[^1].Opened) : null,
        });
    }

    private async Task RespondVisitors(IStatusHandlerContext context, string? page, string? fromText, string? toText,
        string? limitText)
    {
        page = string.IsNullOrWhiteSpace(page) ? null : page.Trim();
        if (page == null)
        {
            await Refuse(context, "page is a guide entry ID.");
            return;
        }

        if (!TryReadRange(fromText, toText, out var from, out var to, out var problem))
        {
            await Refuse(context, problem);
            return;
        }

        if (!TryReadLimit(limitText, DefaultVisitorLimit, MaxVisitorLimit, out var limit))
        {
            await Refuse(context, $"limit is a whole number from 1 to {MaxVisitorLimit}.");
            return;
        }

        var visitors = await await _tasks.OnMainThread(() => _db.GetGuidebookPageVisitorsAsync(page, from, to, limit));
        var names = await Names(visitors.Select(v => v.Player).ToList());
        var list = new JsonArray();
        foreach (var visitor in visitors)
        {
            list.Add(new JsonObject
            {
                ["player"] = visitor.Player.ToString(),
                ["name"] = names.GetValueOrDefault(visitor.Player),
                ["views"] = visitor.Views,
                ["seconds"] = visitor.Seconds,
                ["last_opened"] = IsoTime(visitor.LastOpened),
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["page"] = page,
            ["from"] = from.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["to"] = to.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["visitors"] = list,
        });
    }

    private async Task RespondReports(IStatusHandlerContext context, string? status, string? page, string? beforeText,
        string? limitText)
    {
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        if (status != null && Array.IndexOf(WGGuideReportStatus.All, status) < 0)
        {
            await Refuse(context, $"status is one of {string.Join(", ", WGGuideReportStatus.All)}.");
            return;
        }

        int? before = null;
        if (!string.IsNullOrEmpty(beforeText))
        {
            if (!int.TryParse(beforeText, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            {
                await Refuse(context, "before is a report number.");
                return;
            }

            before = id;
        }

        if (!TryReadLimit(limitText, DefaultReportLimit, MaxReportLimit, out var limit))
        {
            await Refuse(context, $"limit is a whole number from 1 to {MaxReportLimit}.");
            return;
        }

        page = string.IsNullOrWhiteSpace(page) ? null : page.Trim();
        var reports = await await _tasks.OnMainThread(() => _db.GetGuidebookReportsAsync(status, page, before, limit));
        var names = await Names(reports.Select(r => r.Player).Distinct().ToList());
        var list = new JsonArray();
        foreach (var report in reports)
        {
            list.Add(new JsonObject
            {
                ["id"] = report.Id,
                ["player"] = report.Player.ToString(),
                ["name"] = names.GetValueOrDefault(report.Player),
                ["page"] = report.Page,
                ["heading"] = report.Heading,
                ["hash"] = report.PageHash,
                ["text"] = report.Text,
                ["status"] = report.Status,
                ["created"] = IsoTime(report.Created),
                ["handled_by"] = report.HandledByName,
                ["handled_by_user_id"] = report.HandledByUserId?.ToString(),
                ["handled_at"] = report.HandledAt is { } handled ? IsoTime(handled) : null,
                ["reply"] = report.Reply,
                ["reply_seen"] = report.ReplySeen,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["status"] = status,
            ["page"] = page,
            ["reports"] = list,
            ["next_before"] = reports.Count == limit ? (int?) reports[^1].Id : null,
        });
    }

    private async Task RespondDecide(IStatusHandlerContext context)
    {
        DecideBody? body = null;
        try
        {
            body = await context.RequestBodyJsonAsync<DecideBody>();
        }
        catch (Exception)
        {
            // Not JSON: refused below.
        }

        Guid? staffUserId = null;
        if (body?.StaffUserId is { Length: > 0 } staffText)
        {
            if (!Guid.TryParse(staffText, out var parsed))
            {
                await Refuse(context, "staff_user_id is a user id.");
                return;
            }

            staffUserId = parsed;
        }

        if (body?.Id is not { } id || body.Status is not { } status || Array.IndexOf(WGGuideReportStatus.All, status) < 0)
        {
            await Refuse(context,
                $"expected {{\"id\": 1, \"status\": \"{string.Join('|', WGGuideReportStatus.All)}\", \"reply\": \"optional\", \"staff\": \"name\", \"staff_user_id\": \"optional\"}}");
            return;
        }

        var reply = body.Reply;
        var staff = body.Staff;
        var found = await await _tasks.OnMainThread(() => _reports.DecideAsync(id, status, reply, staffUserId, staff));
        if (!found)
        {
            await context.RespondErrorAsync(HttpStatusCode.NotFound);
            return;
        }

        var report = await await _tasks.OnMainThread(() => _db.GetGuidebookReportAsync(id));
        Log.Info($"{staff ?? "The panel"} set guidebook report #{id} to {status}");
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["id"] = id,
            ["status"] = report?.Status ?? status,
            ["reply"] = report?.Reply,
            ["handled_by"] = report?.HandledByName,
            ["handled_at"] = report?.HandledAt is { } handled ? IsoTime(handled) : null,
        });
    }

    /// <summary>The last seen names of these players, for those the database knows.</summary>
    private async Task<Dictionary<Guid, string>> Names(List<Guid> players)
    {
        if (players.Count == 0)
            return new Dictionary<Guid, string>();

        return await await _tasks.OnMainThread(() => _db.GetPlayerNamesAsync(players));
    }

    private static string IsoTime(DateTime time)
    {
        return DateTime.SpecifyKind(time, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
    }

    private static bool TryReadTime(string text, out DateTime time)
    {
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time))
            return false;

        time = DateTime.SpecifyKind(time, DateTimeKind.Utc);
        return true;
    }

    private static bool TryReadLimit(string? text, int fallback, int max, out int limit)
    {
        limit = fallback;
        if (string.IsNullOrEmpty(text))
            return true;

        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out limit) && limit >= 1 && limit <= max;
    }

    private sealed class DecideBody
    {
        [JsonPropertyName("id")] public int? Id { get; set; }
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("reply")] public string? Reply { get; set; }
        [JsonPropertyName("staff")] public string? Staff { get; set; }
        [JsonPropertyName("staff_user_id")] public string? StaffUserId { get; set; }
    }

    private async Task RespondRatings(IStatusHandlerContext context, string? page)
    {
        page = string.IsNullOrWhiteSpace(page) ? null : page.Trim();
        var totals = await await _tasks.OnMainThread(() => _db.GetGuidebookRatingTotalsAsync(page));
        var list = new JsonArray();
        foreach (var total in totals)
        {
            var reasons = new JsonObject();
            foreach (var (reason, count) in total.Reasons)
            {
                reasons[reason] = count;
            }

            list.Add(new JsonObject
            {
                ["page"] = total.Page,
                ["hash"] = total.PageHash,
                ["yes"] = total.Yes,
                ["no"] = total.No,
                ["reasons"] = reasons,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["page"] = page,
            ["ratings"] = list,
        });
    }

    private async Task RespondMisses(IStatusHandlerContext context, string? fromText, string? toText, string? limitText)
    {
        if (!TryReadRange(fromText, toText, out var from, out var to, out var problem))
        {
            await Refuse(context, problem);
            return;
        }

        var limit = DefaultMissLimit;
        if (!string.IsNullOrEmpty(limitText)
            && (!int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1 || limit > MaxMissLimit))
        {
            await Refuse(context, $"limit is a whole number from 1 to {MaxMissLimit}.");
            return;
        }

        var misses = await await _tasks.OnMainThread(() => _db.GetGuidebookSearchMissesAsync(from, to, limit));
        var list = new JsonArray();
        foreach (var miss in misses)
        {
            list.Add(new JsonObject { ["term"] = miss.Term, ["count"] = miss.Count });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["from"] = from.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["to"] = to.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["misses"] = list,
        });
    }

    /// <summary>
    /// Reads a range of UTC days, both ends included. A missing end is today; a missing start is
    /// <see cref="DefaultDays"/> days before the end, the end included.
    /// </summary>
    public static bool TryReadRange(string? fromText, string? toText, out DateTime from, out DateTime to, out string problem)
    {
        from = default;
        problem = string.Empty;
        to = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);

        if (!string.IsNullOrEmpty(toText) && !TryReadDay(toText, out to))
        {
            problem = "to is a day written YYYY-MM-DD.";
            return false;
        }

        from = to.AddDays(1 - DefaultDays);
        if (!string.IsNullOrEmpty(fromText) && !TryReadDay(fromText, out from))
        {
            problem = "from is a day written YYYY-MM-DD.";
            return false;
        }

        if (from > to)
        {
            problem = "from is after to.";
            return false;
        }

        if ((to - from).TotalDays >= MaxDays)
        {
            problem = $"The range is longer than {MaxDays} days.";
            return false;
        }

        return true;
    }

    private static bool TryReadDay(string text, out DateTime day)
    {
        if (!DateTime.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out day))
            return false;

        day = DateTime.SpecifyKind(day.Date, DateTimeKind.Utc);
        return true;
    }

    private static Task Refuse(IStatusHandlerContext context, string message)
    {
        return context.RespondJsonAsync(new JsonObject { ["error"] = "bad_request", ["message"] = message }, HttpStatusCode.BadRequest);
    }
}

using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.LogInvestigator;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server.Symphony;

/// <summary>
/// The log investigator for the SSymphony panel: the names of log types, impacts and categories as the game shows
/// them, and the investigator's scripted reports for any round, built by the same code as the in-game window (the
/// <see cref="LogReportBuilder"/>). Behind the admin API token.
/// </summary>
public sealed partial class SymphonyInvestigateSystem : EntitySystem
{
    /// <summary>GET answers the log types, impacts, categories and report kinds.</summary>
    public const string MetaPath = "/symphony/investigate/meta";

    /// <summary>POST builds one report.</summary>
    public const string ReportPath = "/symphony/investigate/report";

    /// <summary>How long a report may take before it is cancelled.</summary>
    public static readonly TimeSpan ReportTimeout = TimeSpan.FromSeconds(90);

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private IServerDbManager _db = default!;

    /// <summary>1 while a report is being built; only one is at a time.</summary>
    private int _busy;

    /// <summary>What a report request asks for, read from its body.</summary>
    public sealed record ReportRequest(LogReportKind Kind, LogQuery Query, LogPoint? Point, int Radius);

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the work itself hops to the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path != MetaPath && path != ReportPath)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        try
        {
            if (context.RequestMethod != (path == MetaPath ? HttpMethod.Get : HttpMethod.Post))
                await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            else if (path == MetaPath)
                await context.RespondJsonAsync(await _tasks.OnMainThread(() => Meta(_proto)));
            else
                await RespondReport(context);
        }
        catch (Exception e)
        {
            Log.Error($"Investigate endpoint {path} failed: {e}");
            await context.RespondErrorAsync(HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task RespondReport(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root)
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "The body must be a JSON object.");
            return;
        }

        if (ReadRequest(root, out var problem) is not { } request)
        {
            await Refuse(context, HttpStatusCode.BadRequest, "invalid", problem!);
            return;
        }

        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            await Refuse(context, HttpStatusCode.Conflict, "busy", "Another report is being built; try again when it has finished.");
            return;
        }

        var round = request.Query.RoundId;
        try
        {
            using var cancel = new CancellationTokenSource(ReportTimeout);
            var token = cancel.Token;
            var report = await await _tasks.OnMainThread(() => BuildAsync(request, token));
            if (report == null)
                await Refuse(context, HttpStatusCode.NotFound, "not_found", $"There is no round {round}.");
            else
                await context.RespondJsonAsync(report);
        }
        catch (OperationCanceledException)
        {
            Log.Warning($"The {request.Kind} report for round {round} took over {ReportTimeout.TotalSeconds} s and was cancelled.");
            await Refuse(context, HttpStatusCode.GatewayTimeout, "timeout", $"The report took over {ReportTimeout.TotalSeconds} seconds and was cancelled; narrow its window or players.");
        }
        catch (LogReportInputException e)
        {
            await Refuse(context, HttpStatusCode.BadRequest, "invalid", e.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    /// <summary>The report as the endpoint answers it, or null when there is no such round. Starts on the main thread.</summary>
    public async Task<JsonObject?> BuildAsync(ReportRequest request, CancellationToken cancel)
    {
        if (await LogRoundContext.LoadAsync(request.Query.RoundId, _adminLogs, _db, EntityManager, cancel) is not { } round)
            return null;

        var stopwatch = new Robust.Shared.Timing.Stopwatch();
        stopwatch.Start();
        var builder = new LogReportBuilder(_db, EntityManager, _proto, round);
        var report = await builder.Build(request.Kind, request.Query, request.Point, request.Radius, cancel);
        Log.Info($"Built the {request.Kind} report for round {round.RoundId} for the panel in {stopwatch.Elapsed.TotalMilliseconds} ms");
        return ToJson(report, round.RoundId);
    }

    /// <summary>Every log type and impact by name, the categories the investigator groups types by, and the report kinds.</summary>
    public static JsonObject Meta(IPrototypeManager proto)
    {
        var types = new JsonArray();
        foreach (var type in Enum.GetValues<LogType>().Distinct().OrderBy(t => (int) t))
        {
            types.Add(new JsonObject { ["id"] = (int) type, ["name"] = type.ToString() });
        }

        var impacts = new JsonArray();
        foreach (var impact in Enum.GetValues<LogImpact>().Distinct().OrderBy(i => (int) i))
        {
            impacts.Add(new JsonObject { ["id"] = (int) impact, ["name"] = impact.ToString() });
        }

        var categories = new JsonArray();
        foreach (var category in proto.EnumeratePrototypes<WGLogCategoryPrototype>().OrderBy(c => c.Order).ThenBy(c => c.ID, StringComparer.Ordinal))
        {
            var members = new JsonArray();
            foreach (var type in category.Types)
            {
                members.Add((int) type);
            }

            categories.Add(new JsonObject
            {
                ["id"] = category.ID,
                ["name"] = Robust.Shared.Localization.Loc.GetString(category.Name),
                ["order"] = category.Order,
                ["types"] = members,
            });
        }

        var reports = new JsonArray();
        foreach (var kind in Enum.GetValues<LogReportKind>())
        {
            reports.Add(kind.ToString());
        }

        return new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["types"] = types,
            ["impacts"] = impacts,
            ["categories"] = categories,
            ["reports"] = reports,
        };
    }

    /// <summary>
    /// A report as JSON. A line's logs are the ids its search names, when it names ids; a section's are its rows'.
    /// </summary>
    public static JsonObject ToJson(LogReport report, int round)
    {
        var sections = new JsonArray();
        foreach (var section in report.Sections)
        {
            var lines = new JsonArray();
            for (var i = 0; i < section.Lines.Count; i++)
            {
                var ids = section.LineQueries != null && i < section.LineQueries.Count ? section.LineQueries[i]?.Ids : null;
                lines.Add(new JsonObject { ["text"] = section.Lines[i], ["logs"] = Ids(ids) });
            }

            sections.Add(new JsonObject
            {
                ["title"] = section.Title,
                ["lines"] = lines,
                ["logs"] = Ids(section.Rows?.Select(r => r.Id)),
            });
        }

        return new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["kind"] = report.Kind.ToString(),
            ["round"] = round,
            ["title"] = report.Title,
            ["sections"] = sections,
        };
    }

    private static JsonArray? Ids(IEnumerable<int>? ids)
    {
        if (ids == null)
            return null;

        var array = new JsonArray();
        foreach (var id in ids)
        {
            array.Add(id);
        }

        return array;
    }

    /// <summary>The report request in the body with every field checked, or a sentence naming the field at fault.</summary>
    public static ReportRequest? ReadRequest(JsonElement root, out string? problem)
    {
        problem = null;
        var names = string.Join(", ", Enum.GetNames<LogReportKind>());
        if (!root.TryGetProperty("kind", out var kindProp)
            || kindProp.ValueKind != JsonValueKind.String
            || !Enum.GetNames<LogReportKind>().Contains(kindProp.GetString(), StringComparer.OrdinalIgnoreCase))
        {
            problem = $"kind must be one of {names}.";
            return null;
        }

        var kind = Enum.Parse<LogReportKind>(kindProp.GetString()!, true);
        var query = new LogQuery();

        if (!root.TryGetProperty("round", out var round) || round.ValueKind != JsonValueKind.Number || !round.TryGetInt32(out query.RoundId) || query.RoundId <= 0)
        {
            problem = "round must be a round number.";
            return null;
        }

        if (!Seconds(root, "fromSeconds", out query.FromSeconds, out problem)
            || !Seconds(root, "toSeconds", out query.ToSeconds, out problem)
            || !Guids(root, "players", out query.Players, out problem)
            || !Guids(root, "excludePlayers", out query.ExcludePlayers, out problem)
            || !Bool(root, "allPlayers", out query.AllPlayers, out problem)
            || !Ints(root, "entities", out var entities, out problem)
            || !Ints(root, "types", out var types, out problem)
            || !Ints(root, "impacts", out var impacts, out problem)
            || !Int(root, "grid", out query.Grid, out problem)
            || !Int(root, "radius", out var radius, out problem))
            return null;

        if (query.FromSeconds > query.ToSeconds)
        {
            problem = "fromSeconds must not be after toSeconds.";
            return null;
        }

        query.Entities = entities ?? Array.Empty<int>();
        if (types != null)
        {
            if (types.Any(t => !Enum.IsDefined((LogType) t)))
            {
                problem = "types must be log type numbers.";
                return null;
            }

            query.Types = types.Select(t => (LogType) t).ToHashSet();
        }

        if (impacts != null)
        {
            if (impacts.Any(i => !Enum.IsDefined((LogImpact) i)))
            {
                problem = "impacts must be log impact numbers.";
                return null;
            }

            query.Impacts = impacts.Select(i => (LogImpact) i).ToHashSet();
        }

        if (root.TryGetProperty("text", out var text) && text.ValueKind != JsonValueKind.Null)
        {
            if (text.ValueKind != JsonValueKind.String)
            {
                problem = "text must be text or null.";
                return null;
            }

            query.Text = text.GetString();
        }

        LogPoint? point = null;
        if (root.TryGetProperty("point", out var pointProp) && pointProp.ValueKind != JsonValueKind.Null)
        {
            if (ReadPoint(pointProp) is not { } read)
            {
                problem = "point must be null or {\"map\": 1, \"grid\": 2 or null, \"x\": 0.5, \"y\": 0.5, \"at\": \"an ISO 8601 UTC time\"}.";
                return null;
            }

            point = read;
        }

        // The ship is the grid, or the first entity when no grid is given.
        if (kind == LogReportKind.Ship && query.Grid == null && query.Entities.Length > 0)
            query.Grid = query.Entities[0];

        problem = kind switch
        {
            LogReportKind.Timeline or LogReportKind.Deaths when query.Players.Length == 0 => $"A {kind} report needs at least one of players.",
            LogReportKind.Nearby when point == null => "A Nearby report needs a point.",
            LogReportKind.Ship when query.Grid == null => "A Ship report needs a grid, or the ship's entity id first in entities.",
            _ => null,
        };

        return problem == null ? new ReportRequest(kind, query, point, radius ?? 15) : null;
    }

    private static LogPoint? ReadPoint(JsonElement point)
    {
        if (point.ValueKind != JsonValueKind.Object
            || !point.TryGetProperty("map", out var map) || map.ValueKind != JsonValueKind.Number || !map.TryGetInt32(out var mapId)
            || !point.TryGetProperty("x", out var x) || x.ValueKind != JsonValueKind.Number || !x.TryGetSingle(out var posX)
            || !point.TryGetProperty("y", out var y) || y.ValueKind != JsonValueKind.Number || !y.TryGetSingle(out var posY)
            || !float.IsFinite(posX) || !float.IsFinite(posY)
            || !point.TryGetProperty("at", out var at) || at.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when)
            || !Int(point, "grid", out var grid, out _))
            return null;

        return new LogPoint(mapId, grid, posX, posY, when.UtcDateTime);
    }

    /// <summary>A finite number or null (also when absent) under the name.</summary>
    private static bool Seconds(JsonElement root, string name, out double? value, out string? problem)
    {
        value = null;
        problem = null;
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
            return true;

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out var seconds) && double.IsFinite(seconds))
        {
            value = seconds;
            return true;
        }

        problem = $"{name} must be a number of seconds or null.";
        return false;
    }

    private static bool Int(JsonElement root, string name, out int? value, out string? problem)
    {
        value = null;
        problem = null;
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
            return true;

        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out var number))
        {
            value = number;
            return true;
        }

        problem = $"{name} must be a whole number or null.";
        return false;
    }

    private static bool Bool(JsonElement root, string name, out bool value, out string? problem)
    {
        value = false;
        problem = null;
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
            return true;

        if (prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            value = prop.GetBoolean();
            return true;
        }

        problem = $"{name} must be true or false.";
        return false;
    }

    /// <summary>An array of whole numbers under the name; null when it is null or absent.</summary>
    private static bool Ints(JsonElement root, string name, out int[]? values, out string? problem)
    {
        values = null;
        problem = null;
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
            return true;

        var found = new List<int>();
        if (prop.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in prop.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var number))
                {
                    found = null;
                    break;
                }

                found.Add(number);
            }
        }
        else
        {
            found = null;
        }

        if (found == null)
        {
            problem = $"{name} must be a list of whole numbers or null.";
            return false;
        }

        values = found.ToArray();
        return true;
    }

    /// <summary>An array of user ids under the name; empty when it is null or absent.</summary>
    private static bool Guids(JsonElement root, string name, out Guid[] values, out string? problem)
    {
        values = Array.Empty<Guid>();
        problem = null;
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
            return true;

        var found = new List<Guid>();
        if (prop.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in prop.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !Guid.TryParse(item.GetString(), out var id))
                {
                    found = null;
                    break;
                }

                found.Add(id);
            }
        }
        else
        {
            found = null;
        }

        if (found == null)
        {
            problem = $"{name} must be a list of user ids.";
            return false;
        }

        values = found.Distinct().ToArray();
        return true;
    }

    private static async Task<JsonDocument?> ReadBody(IStatusHandlerContext context)
    {
        try
        {
            return await JsonDocument.ParseAsync(context.RequestBody);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Task Refuse(IStatusHandlerContext context, HttpStatusCode code, string error, string message)
    {
        return context.RespondJsonAsync(new JsonObject { ["error"] = error, ["message"] = message }, code);
    }
}

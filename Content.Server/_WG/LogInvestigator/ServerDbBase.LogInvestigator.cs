using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._WG.LogInvestigator;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// The log investigator's queries, and the player position samples behind "who was nearby".
public abstract partial class ServerDbBase
{
    /// <summary>The most a total is counted to; past it the investigator shows "this many or more".</summary>
    public const int InvestigatorCountCap = 100_000;

    /// <summary>The most entities one search can name; the window stops at this many.</summary>
    public const int InvestigatorEntityCap = 20;

    /// <summary>The most log ids one search can ask for, such as the logs behind a report line.</summary>
    public const int InvestigatorIdCap = 500;

    public async Task<(List<LogRow> Rows, bool HasMore, int? Total)> GetInvestigatorLogsAsync(
        LogQuery query, DateTime? roundStart, int? afterId, int limit, bool count, CancellationToken cancel = default, bool newer = false, IReadOnlyCollection<Guid>? gridPlayers = null)
    {
        await using var db = await GetDb(cancel);

        var logs = InvestigatorQuery(db.DbContext, query, roundStart);
        if (query.Grid is { } grid)
        {
            // On the grid: the log names it, or involves someone who was aboard in the window.
            var named = $"({grid}/n";
            var aboard = (gridPlayers ?? Array.Empty<Guid>()).ToList();
            logs = logs.Where(l => l.Message.Contains(named) || l.Players.Any(p => aboard.Contains(p.PlayerUserId)));
        }

        // Counting a text or entity search scans the round twice; those skip the count and show the pages so far.
        var cheap = string.IsNullOrWhiteSpace(query.Text) && query.Entities.Length == 0
                    && string.IsNullOrWhiteSpace(query.ExcludeText) && query.Prototype == null;
        int? total = count && cheap ? await logs.Take(InvestigatorCountCap).CountAsync(cancel) : null;

        if (afterId is { } after)
            logs = query.Ascending || newer ? logs.Where(l => l.Id > after) : logs.Where(l => l.Id < after);

        logs = query.Ascending && !newer ? logs.OrderBy(l => l.Id) : logs.OrderByDescending(l => l.Id);

        var rows = await logs
            .Take(limit + 1)
            .Select(l => new { l.Id, l.Type, l.Impact, l.Date, l.Message, l.Json })
            .ToListAsync(cancel);

        var hasMore = rows.Count > limit;
        if (hasMore)
            rows.RemoveAt(rows.Count - 1);

        var result = rows
            .Select(l => new LogRow(l.Id, l.Type, l.Impact, NormalizeDatabaseTime(l.Date), l.Message, LogRefs(l.Json), LogDamage(l.Json), query.RoundId))
            .ToList();

        return (result, hasMore, total);
    }

    /// <summary>
    /// Stores samples, skipping any already stored for the same player, round and moment, so a batch retried after a
    /// write whose outcome was unknown is not stored twice.
    /// </summary>
    public async Task AddPlayerPositionsAsync(List<WolfgatePlayerPosition> positions, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var fresh = new List<WolfgatePlayerPosition>();
        foreach (var round in positions.GroupBy(p => p.RoundId))
        {
            var times = round.Select(p => p.SampledAt).Distinct().ToList();
            var stored = (await db.DbContext.WolfgatePlayerPosition
                    .Where(p => p.RoundId == round.Key && times.Contains(p.SampledAt))
                    .Select(p => new { p.PlayerUserId, p.SampledAt })
                    .ToListAsync(cancel))
                .Select(p => (p.PlayerUserId, NormalizeDatabaseTime(p.SampledAt)))
                .ToHashSet();

            fresh.AddRange(round.Where(p => !stored.Contains((p.PlayerUserId, p.SampledAt))));
        }

        db.DbContext.WolfgatePlayerPosition.AddRange(fresh);
        await db.DbContext.SaveChangesAsync(cancel);
    }

    public async Task<List<WolfgatePlayerPosition>> GetPlayerPositionsAsync(int roundId, DateTime from, DateTime to, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgatePlayerPosition
            .AsNoTracking()
            .Where(p => p.RoundId == roundId && p.SampledAt >= from && p.SampledAt <= to)
            .OrderBy(p => p.SampledAt)
            .ToListAsync(cancel);

        foreach (var row in rows)
        {
            row.SampledAt = NormalizeDatabaseTime(row.SampledAt);
        }

        return rows;
    }

    /// <summary>
    /// When the round itself began: its first round-start spawn, which comes after the lobby the round row's start
    /// date counts from. Null when the round has none.
    /// </summary>
    public async Task<DateTime?> GetRoundBeganAsync(int roundId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var first = await db.DbContext.AdminLog
            .Where(l => l.RoundId == roundId && l.Type == Content.Shared.Database.LogType.RoundStartJoin)
            .OrderBy(l => l.Id)
            .Select(l => (DateTime?) l.Date)
            .FirstOrDefaultAsync(cancel);

        return first is { } date ? NormalizeDatabaseTime(date) : null;
    }

    /// <summary>Each player's last sampled character name in a round, for rounds whose players have left.</summary>
    public async Task<Dictionary<Guid, string>> GetRoundCharacterNamesAsync(int roundId, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var last = db.DbContext.WolfgatePlayerPosition
            .Where(p => p.RoundId == roundId && p.EntityName != null)
            .GroupBy(p => p.PlayerUserId)
            .Select(g => g.Max(p => p.Id));

        var rows = await db.DbContext.WolfgatePlayerPosition
            .AsNoTracking()
            .Where(p => last.Contains(p.Id))
            .Select(p => new { p.PlayerUserId, p.EntityName })
            .ToListAsync(cancel);

        return rows.Where(r => r.EntityName != null).ToDictionary(r => r.PlayerUserId, r => r.EntityName!);
    }

    /// <summary>One player's position samples in a window, oldest first.</summary>
    public async Task<List<WolfgatePlayerPosition>> GetPlayerTrackAsync(int roundId, Guid player, DateTime from, DateTime to, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgatePlayerPosition
            .AsNoTracking()
            .Where(p => p.RoundId == roundId && p.PlayerUserId == player && p.SampledAt >= from && p.SampledAt <= to)
            .OrderBy(p => p.SampledAt)
            .ToListAsync(cancel);

        foreach (var row in rows)
        {
            row.SampledAt = NormalizeDatabaseTime(row.SampledAt);
        }

        return rows;
    }

    /// <summary>Every sample on a grid in a window, oldest first, for who was aboard a ship.</summary>
    public async Task<List<WolfgatePlayerPosition>> GetGridPositionsAsync(int roundId, int grid, DateTime from, DateTime to, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.WolfgatePlayerPosition
            .AsNoTracking()
            .Where(p => p.RoundId == roundId && p.GridId == grid && p.SampledAt >= from && p.SampledAt <= to)
            .OrderBy(p => p.SampledAt)
            .ToListAsync(cancel);

        foreach (var row in rows)
        {
            row.SampledAt = NormalizeDatabaseTime(row.SampledAt);
        }

        return rows;
    }

    private IQueryable<AdminLog> InvestigatorQuery(ServerDbContext db, LogQuery query, DateTime? roundStart)
    {
        var logs = db.AdminLog.Where(l => l.RoundId == query.RoundId);

        if (query.Ids is { Length: > 0 } wanted)
        {
            var ids = wanted.Take(InvestigatorIdCap).ToList();
            logs = logs.Where(l => ids.Contains(l.Id));
        }

        if (roundStart is { } start)
        {
            if (query.FromSeconds is { } fromSeconds)
            {
                var from = start.AddSeconds(fromSeconds);
                logs = logs.Where(l => l.Date >= from);
            }

            if (query.ToSeconds is { } toSeconds)
            {
                var to = start.AddSeconds(toSeconds);
                logs = logs.Where(l => l.Date <= to);
            }
        }

        if (query.Types != null)
        {
            var types = query.Types.ToList();
            logs = logs.Where(l => types.Contains(l.Type));
        }

        if (query.Impacts != null)
        {
            var impacts = query.Impacts.ToList();
            logs = logs.Where(l => impacts.Contains(l.Impact));
        }

        if (query.Players.Length > 0)
        {
            if (query.AllPlayers)
            {
                foreach (var player in query.Players)
                {
                    var id = player;
                    logs = logs.Where(l => l.Players.Any(p => p.PlayerUserId == id));
                }
            }
            else
            {
                var ids = query.Players.ToList();
                logs = logs.Where(l => l.Players.Any(p => ids.Contains(p.PlayerUserId)));
            }
        }
        else if (!query.IncludeNonPlayers)
        {
            logs = logs.Where(l => l.Players.Count != 0);
        }

        if (query.ExcludePlayers.Length > 0)
        {
            var excluded = query.ExcludePlayers.ToList();
            logs = logs.Where(l => !l.Players.Any(p => excluded.Contains(p.PlayerUserId)));
        }

        if (query.Entities.Length > 0)
            logs = logs.Where(MentionsAny(query.Entities));

        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            var text = query.Text.Trim().ToLower();
            logs = logs.Where(l => l.Message.ToLower().Contains(text));
        }

        if (!string.IsNullOrWhiteSpace(query.ExcludeText))
        {
            var exclude = query.ExcludeText.Trim().ToLower();
            logs = logs.Where(l => !l.Message.ToLower().Contains(exclude));
        }

        // Messages write an entity as "Name (12/n34, Prototype, user)", so the prototype narrows it here; the
        // entities' JSON settles it after reading.
        if (!string.IsNullOrWhiteSpace(query.Prototype))
        {
            var prototype = ", " + query.Prototype.Trim();
            logs = logs.Where(l => l.Message.Contains(prototype));
        }

        return logs;
    }

    /// <summary>Logs whose message names any of these entities, as "(123/n".</summary>
    private static Expression<Func<AdminLog, bool>> MentionsAny(IEnumerable<int> entities)
    {
        var log = Expression.Parameter(typeof(AdminLog), "l");
        var message = Expression.Property(log, nameof(AdminLog.Message));
        var contains = typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

        Expression? body = null;
        foreach (var id in entities.Distinct().Take(InvestigatorEntityCap))
        {
            var test = Expression.Call(message, contains, Expression.Constant($"({id}/n"));
            body = body == null ? test : Expression.OrElse(body, test);
        }

        return Expression.Lambda<Func<AdminLog, bool>>(body ?? Expression.Constant(true), log);
    }

    /// <summary>The entities a log's JSON names, with the positions written beside them.</summary>
    public static LogRef[] LogRefs(JsonDocument json)
    {
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return Array.Empty<LogRef>();

        root.TryGetProperty(AdminLogPositionKey, out var positions);
        var refs = new List<LogRef>();
        foreach (var property in root.EnumerateObject())
        {
            var value = property.Value;
            if (value.ValueKind != JsonValueKind.Object
                || !value.TryGetProperty("id", out var idElement)
                || !TryInt(idElement, out var id))
                continue;

            var name = value.TryGetProperty("name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String
                ? nameElement.GetString()
                : null;
            Guid? player = value.TryGetProperty("player", out var playerElement)
                           && playerElement.ValueKind == JsonValueKind.String
                           && Guid.TryParse(playerElement.GetString(), out var guid)
                ? guid
                : null;

            int? map = null, grid = null;
            float? x = null, y = null;
            if (positions.ValueKind == JsonValueKind.Object
                && positions.TryGetProperty(property.Name, out var pos)
                && pos.ValueKind == JsonValueKind.Object)
            {
                map = pos.TryGetProperty("map", out var m) && TryInt(m, out var mapId) ? mapId : null;
                grid = pos.TryGetProperty("grid", out var g) && TryInt(g, out var gridId) ? gridId : null;
                x = pos.TryGetProperty("x", out var px) && TryFloat(px, out var posX) ? posX : null;
                y = pos.TryGetProperty("y", out var py) && TryFloat(py, out var posY) ? posY : null;
            }

            var prototype = value.TryGetProperty("prototype", out var protoElement) && protoElement.ValueKind == JsonValueKind.String
                ? protoElement.GetString()
                : null;
            var admin = value.TryGetProperty("admin", out var adminElement) && adminElement.ValueKind == JsonValueKind.True;

            refs.Add(new LogRef(property.Name, id, name, player, map, grid, x, y, prototype, admin));
        }

        return refs.ToArray();
    }

    /// <summary>Reads a whole number; the Try getters throw on a value that is not a number, such as a prototype id.</summary>
    private static bool TryInt(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value);
    }

    private static bool TryFloat(JsonElement element, out float value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetSingle(out value);
    }

    /// <summary>The "damage" a log's JSON records, if any.</summary>
    public static float? LogDamage(JsonDocument json)
    {
        return json.RootElement.ValueKind == JsonValueKind.Object
               && json.RootElement.TryGetProperty("damage", out var damage)
               && damage.ValueKind == JsonValueKind.Number
            ? damage.GetSingle()
            : null;
    }

    /// <summary>The JSON key admin logs keep entity positions under (AdminLogManager.WGPositions).</summary>
    public const string AdminLogPositionKey = "wgPos";
}

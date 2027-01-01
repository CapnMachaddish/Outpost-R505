using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Web;
using Content.Server._WG.Dials;
using Content.Server.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.Symphony;

/// <summary>
/// The dials for the SSymphony panel. The game says what there is to set, with its name, help, range and when a change
/// counts, and the panel draws that, so a new dial needs no new panel. Behind the admin API token.
/// </summary>
public sealed partial class SymphonyDialsSystem : EntitySystem
{
    /// <summary>GET lists the dials, POST turns some of them, all or none.</summary>
    public const string DialsPath = "/symphony/dials";

    /// <summary>GET lists changes, the newest first: ?dial=, ?before= and ?limit=.</summary>
    public const string HistoryPath = "/symphony/dials/history";

    /// <summary>POST sets a dial back to what it was before a change.</summary>
    public const string UndoPath = "/symphony/dials/undo";

    private const int MostHistory = 200;
    private const int MostChanges = 500;

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGDialSystem _dials = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the dials belong to the main one.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path is not (DialsPath or HistoryPath or UndoPath))
            return false;

        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        switch (path)
        {
            case DialsPath when context.RequestMethod == HttpMethod.Get:
                await context.RespondJsonAsync(await _tasks.OnMainThread(Snapshot));
                break;
            case DialsPath when context.RequestMethod == HttpMethod.Post:
                await TurnAsync(context);
                break;
            case HistoryPath when context.RequestMethod == HttpMethod.Get:
                await HistoryAsync(context);
                break;
            case UndoPath when context.RequestMethod == HttpMethod.Post:
                await UndoAsync(context);
                break;
            default:
                await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
                break;
        }

        return true;
    }

    private async Task TurnAsync(IStatusHandlerContext context)
    {
        var body = await ReadAsync<TurnBody>(context);
        if (body?.Actor is not { Length: > 0 } actor || body.Changes is not { Count: > 0 and <= MostChanges } changes || changes.Any(change => string.IsNullOrEmpty(change?.Dial)))
        {
            await context.RespondAsync("expected {\"actor\": \"name\", \"note\": \"\", \"changes\": [{\"dial\": \"id\", \"value\": \"as text, or null for the default\"}]}", HttpStatusCode.BadRequest);
            return;
        }

        var wanted = changes.Select(change => (change.Dial!, change.Value)).ToList();
        await RespondAsync(context, await await _tasks.OnMainThread(() => _dials.Change(wanted, actor, body.Note ?? "")));
    }

    private async Task UndoAsync(IStatusHandlerContext context)
    {
        var body = await ReadAsync<UndoBody>(context);
        if (body?.Actor is not { Length: > 0 } actor || body.Id is not { } id)
        {
            await context.RespondAsync("expected {\"actor\": \"name\", \"id\": 1}", HttpStatusCode.BadRequest);
            return;
        }

        if (await await _tasks.OnMainThread(() => _dials.Undo(id, actor)) is { } result)
            await RespondAsync(context, result);
        else
            await context.RespondErrorAsync(HttpStatusCode.NotFound);
    }

    private async Task HistoryAsync(IStatusHandlerContext context)
    {
        var query = HttpUtility.ParseQueryString(context.Url.Query);
        var dial = query["dial"] is { Length: > 0 } wanted ? wanted : null;
        int? before = int.TryParse(query["before"], out var last) ? last : null;
        var limit = int.TryParse(query["limit"], out var most) ? Math.Clamp(most, 1, MostHistory) : 50;
        var changes = await _dials.History(dial, before, limit);
        await context.RespondJsonAsync(new HistoryResponse
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Changes = changes.Select(Entry).ToList(),
            Before = changes.Count == limit ? changes[^1].Id : null,
        });
    }

    private static async Task RespondAsync(IStatusHandlerContext context, WGDialResult result)
    {
        await context.RespondJsonAsync(new TurnResponse
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Ok = result.Ok,
            Refusals = new Dictionary<string, string>(result.Refusals),
            Changes = result.Changes.Select(Entry).ToList(),
        }, result.Ok ? HttpStatusCode.OK : HttpStatusCode.Conflict);
    }

    private static async Task<T?> ReadAsync<T>(IStatusHandlerContext context) where T : class
    {
        try
        {
            return await context.RequestBodyJsonAsync<T>();
        }
        catch (Exception)
        {
            // Not JSON, which the caller answers.
            return null;
        }
    }

    private DialsResponse Snapshot()
    {
        return new DialsResponse
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Loaded = _dials.Loaded,
            Dials = _dials.Dials.Values.Select(dial => new DialEntry
            {
                Id = dial.Id,
                Group = dial.About.Group,
                GroupName = dial.Group,
                Name = dial.Name,
                Help = dial.Help,
                Row = dial.Row?.Id,
                RowName = dial.Row?.Name,
                Kind = dial.Kind,
                Min = double.IsInfinity(dial.About.Min) ? null : dial.About.Min,
                Max = double.IsInfinity(dial.About.Max) ? null : dial.About.Max,
                Choices = dial.Choices,
                Effect = dial.About.Effect,
                EffectName = dial.Effect,
                Default = dial.Default,
                Value = dial.Value,
                Set = dial.Setting?.Value,
                ChangedBy = dial.Setting?.By,
                ChangedAt = dial.Setting?.At,
            }).ToList(),
        };
    }

    private static ChangeEntry Entry(WolfgateDialChange change)
    {
        return new ChangeEntry
        {
            Id = change.Id,
            Dial = change.Dial,
            Old = change.OldValue,
            New = change.NewValue,
            By = change.ChangedBy,
            At = change.ChangedAt,
            Note = change.Note,
        };
    }

    private sealed class TurnBody
    {
        [JsonPropertyName("actor")] public string? Actor { get; set; }
        [JsonPropertyName("note")] public string? Note { get; set; }
        [JsonPropertyName("changes")] public List<TurnEntry>? Changes { get; set; }
    }

    private sealed class TurnEntry
    {
        [JsonPropertyName("dial")] public string? Dial { get; set; }
        [JsonPropertyName("value")] public string? Value { get; set; }
    }

    private sealed class UndoBody
    {
        [JsonPropertyName("actor")] public string? Actor { get; set; }
        [JsonPropertyName("id")] public int? Id { get; set; }
    }

    private sealed class TurnResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }
        [JsonPropertyName("ok")] public bool Ok { get; set; }
        [JsonPropertyName("refusals")] public Dictionary<string, string> Refusals { get; set; } = new();
        [JsonPropertyName("changes")] public List<ChangeEntry> Changes { get; set; } = new();
    }

    private sealed class HistoryResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }
        [JsonPropertyName("changes")] public List<ChangeEntry> Changes { get; set; } = new();

        /// <summary>What to ask with for the next page, or null on the last.</summary>
        [JsonPropertyName("before")] public int? Before { get; set; }
    }

    private sealed class ChangeEntry
    {
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("dial")] public string Dial { get; set; } = "";

        /// <summary>Null stands for the default, here and in the next.</summary>
        [JsonPropertyName("old")] public string? Old { get; set; }
        [JsonPropertyName("new")] public string? New { get; set; }
        [JsonPropertyName("by")] public string By { get; set; } = "";
        [JsonPropertyName("at")] public DateTime At { get; set; }
        [JsonPropertyName("note")] public string Note { get; set; } = "";
    }

    private sealed class DialsResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }

        /// <summary>False until the changes kept in the database are in force. None can be made before that.</summary>
        [JsonPropertyName("loaded")] public bool Loaded { get; set; }
        [JsonPropertyName("dials")] public List<DialEntry> Dials { get; set; } = new();
    }

    private sealed class DialEntry
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("group")] public string Group { get; set; } = "";
        [JsonPropertyName("group_name")] public string GroupName { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("help")] public string Help { get; set; } = "";
        [JsonPropertyName("row")] public string? Row { get; set; }
        [JsonPropertyName("row_name")] public string? RowName { get; set; }
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("min")] public double? Min { get; set; }
        [JsonPropertyName("max")] public double? Max { get; set; }
        [JsonPropertyName("choices")] public IReadOnlyList<string>? Choices { get; set; }
        [JsonPropertyName("effect")] public string Effect { get; set; } = "";
        [JsonPropertyName("effect_name")] public string EffectName { get; set; } = "";
        [JsonPropertyName("default")] public string Default { get; set; } = "";

        /// <summary>What it is now, whoever set it.</summary>
        [JsonPropertyName("value")] public string Value { get; set; } = "";

        /// <summary>What staff set it to, or null.</summary>
        [JsonPropertyName("set")] public string? Set { get; set; }
        [JsonPropertyName("changed_by")] public string? ChangedBy { get; set; }
        [JsonPropertyName("changed_at")] public DateTime? ChangedAt { get; set; }
    }
}

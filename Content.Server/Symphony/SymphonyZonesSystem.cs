using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Shards;
using Content.Shared.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;

namespace Content.Server.Symphony;

/// <summary>
/// The zones of this server and what load control holds back, for the SSymphony panel. The panel asks for more to be held
/// back where it sees that another server on the same computer is short of time. Behind the admin API token.
/// </summary>
public sealed partial class SymphonyZonesSystem : EntitySystem
{
    /// <summary>GET answers the zones and the state of load control.</summary>
    public const string ZonesPath = "/symphony/zones";

    /// <summary>POST asks for a step to be held back at least, for a minute.</summary>
    public const string LoadPath = "/symphony/zones/load";

    /// <summary>POST wakes, stores or saves one zone.</summary>
    public const string ActPath = "/symphony/zones/act";

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private WGShardLoadSystem _load = default!;
    [Dependency] private WGShardSystem _shards = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the zones belong to the main one.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path is not (ZonesPath or LoadPath or ActPath))
            return false;

        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        switch (path)
        {
            case ZonesPath when context.RequestMethod == HttpMethod.Get:
                await context.RespondJsonAsync(await _tasks.OnMainThread(Snapshot));
                break;
            case LoadPath when context.RequestMethod == HttpMethod.Post:
                await AskAsync(context);
                break;
            case ActPath when context.RequestMethod == HttpMethod.Post:
                await ActAsync(context);
                break;
            default:
                await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
                break;
        }

        return true;
    }

    private async Task AskAsync(IStatusHandlerContext context)
    {
        var body = await ReadAsync<AskBody>(context);
        if (body?.Step is not { } step || step is < (int) WGShardLoadStep.None or > (int) WGShardLoadStep.Quiet)
        {
            await context.RespondAsync("expected {\"step\": 0 to 4}", HttpStatusCode.BadRequest);
            return;
        }

        await context.RespondJsonAsync(await _tasks.OnMainThread(() =>
        {
            _load.Ask((WGShardLoadStep) step);
            return Snapshot();
        }));
    }

    private async Task ActAsync(IStatusHandlerContext context)
    {
        var body = await ReadAsync<ActBody>(context);
        if (body?.Actor is not { Length: > 0 } actor || !Guid.TryParse(body.Zone, out var zone) || body.Action is not ("wake" or "store" or "save"))
        {
            await context.RespondAsync("expected {\"actor\": \"name\", \"zone\": \"id\", \"action\": \"wake, store or save\"}", HttpStatusCode.BadRequest);
            return;
        }

        switch (await _tasks.OnMainThread(() => Act(actor, zone, body.Action)))
        {
            case null:
                await context.RespondErrorAsync(HttpStatusCode.NotFound);
                break;
            case false:
                await context.RespondErrorAsync(HttpStatusCode.Conflict);
                break;
            default:
                await context.RespondJsonAsync(await _tasks.OnMainThread(Snapshot));
                break;
        }
    }

    /// <summary>Does something with a zone. False if it can't be done now, null if there is no such zone.</summary>
    public bool? Act(string actor, Guid zone, string action)
    {
        if (!_shards.TryGetShard(zone, out var shard))
            return null;

        // Nothing is done to zones while they are off, so it would only wait.
        if (!_cfg.GetCVar(WGShardCVars.Enabled))
            return false;

        var done = action switch
        {
            "wake" => Wake(shard),
            "store" => _shards.Store(shard),
            "save" => _shards.Blink(shard),
            _ => false,
        };
        if (done)
            _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{actor} had {shard.ToString()} {action} from the panel");
        return done;
    }

    private bool Wake(WGShard shard)
    {
        if (shard.Goal == WGShardGoal.Gone)
            return false;

        _shards.Wake(shard);
        return true;
    }

    public ZonesResponse Snapshot()
    {
        var people = _shards.CountPeople();
        return new ZonesResponse
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Enabled = _cfg.GetCVar(WGShardCVars.Enabled),
            Ready = _shards.Ready && _shards.Listed,
            Load = new LoadEntry
            {
                Step = (int) _load.Step,
                Own = (int) _load.Own,
                Asked = (int) _load.Asked,
                TickMs = Math.Round(_load.TickMs, 2),
                StrainMs = Math.Round(_load.StrainMs, 1),
                FreeGb = _load.FreeGb is { } free ? Math.Round(free, 2) : null,
            },
            Zones = _shards.Shards.Select(shard => Entry(shard, people.GetValueOrDefault(shard))).ToList(),
        };
    }

    private ZoneEntry Entry(WGShard shard, int people)
    {
        return new ZoneEntry
        {
            Id = $"{shard.Id}",
            Kind = shard.Kind.Id,
            State = $"{shard.State}",
            People = people,
            Things = shard.Things,
            Files = shard.Files.Count,
            SavedAt = shard.File is { } file ? WGShardStore.WrittenAt(file) : null,
            EmptySeconds = shard.EmptySince is { } since ? Math.Round((_timing.CurTime - since).TotalSeconds) : null,
            Fault = shard.Fault,
            Work = shard.Work.ToDictionary(work => $"{work.Key}".ToLowerInvariant(), work => new WorkEntry
            {
                Ms = Math.Round(work.Value.Ms, 1),
                Longest = Math.Round(work.Value.Longest, 1),
                Ticks = work.Value.Ticks,
            }),
        };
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

    private sealed class AskBody
    {
        [JsonPropertyName("step")] public int? Step { get; set; }
    }

    private sealed class ActBody
    {
        [JsonPropertyName("actor")] public string? Actor { get; set; }
        [JsonPropertyName("zone")] public string? Zone { get; set; }
        [JsonPropertyName("action")] public string? Action { get; set; }
    }

    public sealed class ZonesResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }

        /// <summary>Whether this server runs zones.</summary>
        [JsonPropertyName("enabled")] public bool Enabled { get; set; }

        /// <summary>False until the server has practised and read its list of zones.</summary>
        [JsonPropertyName("ready")] public bool Ready { get; set; }
        [JsonPropertyName("load")] public LoadEntry Load { get; set; } = new();
        [JsonPropertyName("zones")] public List<ZoneEntry> Zones { get; set; } = new();
    }

    public sealed class LoadEntry
    {
        /// <summary>What is held back: 0 nothing, 1 new homes, 2 new wild zones, 3 empty zones leave soon, 4 animals and events.</summary>
        [JsonPropertyName("step")] public int Step { get; set; }

        /// <summary>What this server would hold back by itself.</summary>
        [JsonPropertyName("own")] public int Own { get; set; }

        /// <summary>What the panel has asked for, 0 once that is a minute ago.</summary>
        [JsonPropertyName("asked")] public int Asked { get; set; }
        [JsonPropertyName("tick_ms")] public double TickMs { get; set; }

        /// <summary>How much of it staff add to try load control out.</summary>
        [JsonPropertyName("strain_ms")] public double StrainMs { get; set; }

        /// <summary>Gigabytes left on the computer, or null if that isn't known yet.</summary>
        [JsonPropertyName("free_gb")] public double? FreeGb { get; set; }
    }

    public sealed class ZoneEntry
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("state")] public string State { get; set; } = "";

        /// <summary>People whose home it is for the moment, on the server or not.</summary>
        [JsonPropertyName("people")] public int People { get; set; }
        [JsonPropertyName("things")] public int Things { get; set; }
        [JsonPropertyName("files")] public int Files { get; set; }

        /// <summary>When the file that counts was written, or null if it was never saved.</summary>
        [JsonPropertyName("saved_at")] public DateTime? SavedAt { get; set; }
        [JsonPropertyName("empty_seconds")] public double? EmptySeconds { get; set; }
        [JsonPropertyName("fault")] public string? Fault { get; set; }

        /// <summary>What the last of each kind of work cost: make, save, load, delete.</summary>
        [JsonPropertyName("work")] public Dictionary<string, WorkEntry> Work { get; set; } = new();
    }

    public sealed class WorkEntry
    {
        [JsonPropertyName("ms")] public double Ms { get; set; }

        /// <summary>The most one tick had to wait for it.</summary>
        [JsonPropertyName("longest")] public double Longest { get; set; }
        [JsonPropertyName("ticks")] public int Ticks { get; set; }
    }
}

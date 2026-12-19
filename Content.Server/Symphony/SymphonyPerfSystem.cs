using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Web;
using Content.Server._WG.PerfProbe;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Configuration;

namespace Content.Server.Symphony;

/// <summary>
/// The server's performance for the SSymphony panel, behind the admin API token. GET /symphony/perf?after=&lt;seq&gt;
/// answers the seconds since the last one the panel saw; GET /symphony/perf/detail the tables of what the time and the
/// entities go to, which are only built while they are being asked for.
/// </summary>
public sealed partial class SymphonyPerfSystem : EntitySystem
{
    /// <summary>Status host path that answers the latest seconds.</summary>
    public const string PerfPath = "/symphony/perf";

    /// <summary>Status host path that answers the tables.</summary>
    public const string DetailPath = "/symphony/perf/detail";

    private const int MaxSeconds = 600;

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGPerfProbeSystem _probe = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread and reads only what the probe has published, so it answers through a stall.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path is not (PerfPath or DetailPath))
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;
        if (context.RequestMethod != HttpMethod.Get)
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        if (path == DetailPath)
        {
            _probe.Watch();
            var detail = _probe.Detail;
            await context.RespondJsonAsync(new DetailResponse { Ready = detail != null, Detail = detail });
            return true;
        }

        var query = HttpUtility.ParseQueryString(context.Url.Query);
        long.TryParse(query["after"], out var after);
        var limit = int.TryParse(query["limit"], out var l) ? Math.Clamp(l, 1, MaxSeconds) : MaxSeconds;
        var fast = _probe.Fast;
        await context.RespondJsonAsync(new PerfResponse
        {
            Boot = _probe.Boot,
            Latest = fast?.Latest ?? 0,
            Oldest = fast?.Oldest ?? 0,
            TickRate = fast?.TickRate ?? 0,
            BudgetMs = fast?.BudgetMs ?? 0,
            Paused = _probe.SimulationPaused,
            LastTickAgeMs = Math.Round(_probe.SinceLastTick.TotalMilliseconds),
            SystemsTimed = fast?.SystemsTimed ?? false,
            BinEdgesMs = after <= 0 ? WGPerfClock.EdgesMs : null,
            Meta = after <= 0 ? _probe.Meta : null,
            Seconds = fast?.Since(after, limit) ?? [],
        });
        return true;
    }

    private sealed class PerfResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; } = SharedSymphony.ModuleVersion;
        [JsonPropertyName("boot")] public long Boot { get; set; }
        [JsonPropertyName("latest")] public long Latest { get; set; }
        [JsonPropertyName("oldest")] public long Oldest { get; set; }
        [JsonPropertyName("tick_rate")] public int TickRate { get; set; }
        [JsonPropertyName("budget_ms")] public double BudgetMs { get; set; }
        [JsonPropertyName("paused")] public bool Paused { get; set; }
        [JsonPropertyName("last_tick_age_ms")] public double LastTickAgeMs { get; set; }
        [JsonPropertyName("systems_timed")] public bool SystemsTimed { get; set; }
        [JsonPropertyName("bin_edges_ms")] public double[]? BinEdgesMs { get; set; }
        [JsonPropertyName("meta")] public WGPerfMeta? Meta { get; set; }
        [JsonPropertyName("seconds")] public WGPerfSecond[] Seconds { get; set; } = [];
    }

    private sealed class DetailResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; } = SharedSymphony.ModuleVersion;
        [JsonPropertyName("ready")] public bool Ready { get; set; }
        [JsonPropertyName("detail")] public WGPerfDetail? Detail { get; set; }
    }
}

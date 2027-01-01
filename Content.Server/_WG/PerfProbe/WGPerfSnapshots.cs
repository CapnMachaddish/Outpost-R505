using System.Linq;
using System.Text.Json.Serialization;

namespace Content.Server._WG.PerfProbe;

// What the probe publishes and /symphony/perf answers with. Built on the main thread and never changed after, so the
// status host's thread can read them.

/// <summary>What is running and on what; only changes with a restart.</summary>
public sealed class WGPerfMeta
{
    [JsonPropertyName("runtime")] public string Runtime { get; init; } = "";
    [JsonPropertyName("server_gc")] public bool ServerGc { get; init; }
    [JsonPropertyName("concurrent_gc")] public bool ConcurrentGc { get; init; }
    [JsonPropertyName("cpus")] public int Cpus { get; init; }
    [JsonPropertyName("engine")] public string Engine { get; init; } = "";
    [JsonPropertyName("build")] public string Build { get; init; } = "";
}

/// <summary>A name and the milliseconds it took.</summary>
public sealed class WGPerfShare
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("ms")] public double Ms { get; init; }
}

/// <summary>One tick that ran over budget, and what took the most of it.</summary>
public sealed class WGPerfSlowTick
{
    [JsonPropertyName("tick")] public uint Tick { get; init; }
    [JsonPropertyName("at")] public long At { get; init; }
    [JsonPropertyName("ms")] public double Ms { get; init; }
    [JsonPropertyName("gc_ms")] public double GcMs { get; init; }
    [JsonPropertyName("top")] public WGPerfShare[] Top { get; init; } = [];
}

/// <summary>About a second of the server: how its ticks ran, and what moved meanwhile.</summary>
public sealed class WGPerfSecond
{
    [JsonPropertyName("seq")] public long Seq { get; init; }
    [JsonPropertyName("at")] public long At { get; init; }
    [JsonPropertyName("span_ms")] public double SpanMs { get; init; }
    [JsonPropertyName("ticks")] public int Ticks { get; init; }

    // The work in each tick; null when the engine's timers could not be read.
    [JsonPropertyName("tick_min")] public double? TickMin { get; init; }
    [JsonPropertyName("tick_avg")] public double? TickAvg { get; init; }
    [JsonPropertyName("tick_p95")] public double? TickP95 { get; init; }
    [JsonPropertyName("tick_max")] public double? TickMax { get; init; }
    [JsonPropertyName("over")] public int Over { get; init; }

    /// <summary>Bin number and count, for the bins that have any.</summary>
    [JsonPropertyName("bins")] public int[][] Bins { get; init; } = [];
    [JsonPropertyName("areas")] public WGPerfShare[] Areas { get; init; } = [];
    [JsonPropertyName("slow")] public WGPerfSlowTick[] Slow { get; init; } = [];

    // As it stood when the second closed.
    [JsonPropertyName("entities")] public int Entities { get; init; }
    [JsonPropertyName("players")] public int Players { get; init; }
    [JsonPropertyName("round_id")] public int RoundId { get; init; }
    [JsonPropertyName("run_level")] public int RunLevel { get; init; }
    [JsonPropertyName("ws_bytes")] public long WorkingSet { get; init; }

    /// <summary>Managed memory in use as of the last garbage collection, so it holds still between them.</summary>
    [JsonPropertyName("heap_bytes")] public long Heap { get; init; }
    [JsonPropertyName("threads")] public int Threads { get; init; }
    [JsonPropertyName("queue")] public long Queue { get; init; }
    [JsonPropertyName("awake_bodies")] public int AwakeBodies { get; init; }
    [JsonPropertyName("npcs")] public int Npcs { get; init; }

    // Over the second.
    [JsonPropertyName("spawned")] public long Spawned { get; init; }
    [JsonPropertyName("deleted")] public long Deleted { get; init; }
    [JsonPropertyName("cpu_ms")] public double CpuMs { get; init; }
    [JsonPropertyName("alloc_bytes")] public long Allocated { get; init; }
    [JsonPropertyName("gc")] public int[] Collections { get; init; } = [];
    [JsonPropertyName("gc_pause_ms")] public double GcPauseMs { get; init; }
    [JsonPropertyName("contentions")] public long Contentions { get; init; }
    [JsonPropertyName("sent_bytes")] public long SentBytes { get; init; }
    [JsonPropertyName("recv_bytes")] public long ReceivedBytes { get; init; }
    [JsonPropertyName("sent_packets")] public long SentPackets { get; init; }
    [JsonPropertyName("recv_packets")] public long ReceivedPackets { get; init; }
}

/// <summary>The last couple of minutes, oldest first, with the tick settings they ran under.</summary>
public sealed record WGPerfFast(WGPerfSecond[] Seconds, int TickRate, double BudgetMs, bool SystemsTimed)
{
    public long Latest => Seconds.Length == 0 ? 0 : Seconds[^1].Seq;
    public long Oldest => Seconds.Length == 0 ? 0 : Seconds[0].Seq;

    /// <summary>The seconds after a sequence number, oldest first, at most the newest <paramref name="limit"/>.</summary>
    public WGPerfSecond[] Since(long after, int limit)
    {
        return Seconds.Where(s => s.Seq > after).TakeLast(limit).ToArray();
    }
}

/// <summary>What one timed part of the tick cost over the window.</summary>
public sealed class WGPerfCost
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("ms")] public double Ms { get; init; }
    [JsonPropertyName("updates")] public long Updates { get; init; }
}

/// <summary>How many there are of something, and how that has moved.</summary>
public sealed class WGPerfCount
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("count")] public int Count { get; init; }

    /// <summary>Change over the last whole minute.</summary>
    [JsonPropertyName("d1m")] public int LastMinute { get; init; }

    /// <summary>Change since about ten minutes ago, or since counting began.</summary>
    [JsonPropertyName("d10m")] public int TenMinutes { get; init; }

    /// <summary>Made in the last whole minute; prototypes only.</summary>
    [JsonPropertyName("spawned")] public int Spawned { get; init; }

    /// <summary>Deleted in the last whole minute; prototypes only.</summary>
    [JsonPropertyName("deleted")] public int Deleted { get; init; }
}

/// <summary>Entities in one sort of place.</summary>
public sealed class WGPerfPlace
{
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("active")] public int Active { get; init; }
    [JsonPropertyName("paused")] public int Paused { get; init; }
}

/// <summary>Entities on one grid or map.</summary>
public sealed class WGPerfGrid
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("count")] public int Count { get; init; }
}

/// <summary>The last full count of where entities are. It is spread over many ticks, so it is older than the rest.</summary>
public sealed class WGPerfWalk
{
    [JsonPropertyName("age_ms")] public double AgeMs { get; init; }
    [JsonPropertyName("total")] public int Total { get; init; }
    [JsonPropertyName("contained")] public int Contained { get; init; }
    [JsonPropertyName("stasis_grids")] public int StasisGrids { get; init; }
    [JsonPropertyName("stasis_entities")] public int StasisEntities { get; init; }
    [JsonPropertyName("kinds")] public WGPerfPlace[] Kinds { get; init; } = [];
    [JsonPropertyName("grids")] public WGPerfGrid[] Grids { get; init; } = [];
    [JsonPropertyName("maps")] public WGPerfGrid[] Maps { get; init; } = [];
}

/// <summary>One sort of client message: how many were handled over the window and how long they took.</summary>
public sealed class WGPerfMessage
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("count")] public int Count { get; init; }
    [JsonPropertyName("ms")] public double Ms { get; init; }
}

/// <summary>Atmos work waiting, on grids with a player near and on the rest.</summary>
public sealed class WGPerfAtmos
{
    [JsonPropertyName("measure")] public string Measure { get; init; } = "";
    [JsonPropertyName("attended")] public int Attended { get; init; }
    [JsonPropertyName("rest")] public int Rest { get; init; }
}

/// <summary>The heavier tables, built every few seconds while someone is looking.</summary>
public sealed class WGPerfDetail
{
    [JsonPropertyName("at")] public long At { get; init; }
    [JsonPropertyName("window_ms")] public double WindowMs { get; init; }
    [JsonPropertyName("ticks")] public int Ticks { get; init; }
    [JsonPropertyName("systems_timed")] public bool SystemsTimed { get; init; }
    [JsonPropertyName("systems")] public WGPerfCost[] Systems { get; init; } = [];
    [JsonPropertyName("components")] public WGPerfCount[] Components { get; init; } = [];
    [JsonPropertyName("component_types")] public int ComponentTypes { get; init; }
    [JsonPropertyName("component_total")] public long ComponentTotal { get; init; }
    [JsonPropertyName("prototypes")] public WGPerfCount[] Prototypes { get; init; } = [];
    [JsonPropertyName("prototype_kinds")] public int PrototypeKinds { get; init; }
    [JsonPropertyName("walk")] public WGPerfWalk? Walk { get; init; }
    [JsonPropertyName("world")] public Dictionary<string, int> World { get; init; } = new();
    [JsonPropertyName("atmos")] public WGPerfAtmos[] Atmos { get; init; } = [];
    [JsonPropertyName("heap")] public Dictionary<string, long> Heap { get; init; } = new();
    [JsonPropertyName("messages")] public WGPerfMessage[] Messages { get; init; } = [];

    /// <summary>Every player's ping in milliseconds, lowest first, without names.</summary>
    [JsonPropertyName("pings")] public int[] Pings { get; init; } = [];
}

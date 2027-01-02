using System.Threading.Tasks;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shards;

/// <summary>Where a zone is in its life.</summary>
public enum WGShardState : byte
{
    /// <summary>On disk and nowhere else. Time stands still in it.</summary>
    Stored,

    /// <summary>Wanted, and waiting for its turn to be built.</summary>
    Queued,

    /// <summary>Being made or loaded, a slice a tick.</summary>
    Building,

    /// <summary>A map like any other.</summary>
    Awake,

    /// <summary>Standing still while it is saved, with people in it.</summary>
    Blinking,

    /// <summary>Being saved and then deleted. Nobody may enter.</summary>
    Leaving,

    /// <summary>Deleted, files and all.</summary>
    Gone,
}

/// <summary>What a zone should become. The system gets it there once whatever it is doing now is over.</summary>
public enum WGShardGoal : byte
{
    Stored,
    Awake,
    Gone,
}

/// <summary>One zone: where it is in its life, its map while it has one, and its files.</summary>
public sealed class WGShard(Guid id, ProtoId<WGShardKindPrototype> kind, int seed)
{
    public readonly Guid Id = id;
    public readonly ProtoId<WGShardKindPrototype> Kind = kind;

    /// <summary>The number its ground was made from.</summary>
    public readonly int Seed = seed;

    /// <summary>Names of its files. The last one counts, the others are in the order in which they stopped counting.</summary>
    public readonly List<string> Files = new();

    /// <summary>The files that counted when the last rounds began, oldest first. Kept so that a rollback finds them.</summary>
    internal readonly List<string> Rounds = new();

    /// <summary>The bodies in each of its files by their number, and whose they are. An empty ID is nobody's.</summary>
    internal readonly Dictionary<string, Dictionary<Guid, Guid>> People = new();

    /// <summary>What was noted of it when each of its files was the one that counts.</summary>
    internal readonly Dictionary<string, string> Notes = new();

    /// <summary>
    /// What the game mode has to know of it while it is on disk. This module doesn't look into it. Changed with
    /// <see cref="WGShardSystem.SetNote"/>.
    /// </summary>
    public string Note { get; internal set; } = "";

    /// <summary>What the last of each kind of work cost.</summary>
    public readonly Dictionary<WGShardPhase, WGShardWork> Work = new();

    public WGShardState State { get; internal set; } = WGShardState.Queued;

    public WGShardGoal Goal { get; internal set; } = WGShardGoal.Awake;

    public EntityUid? Map { get; internal set; }

    /// <summary>Things in it when it was last saved or loaded.</summary>
    public int Things { get; internal set; }

    /// <summary>Why the last piece of work on it failed, or null. Cleared when the next one starts.</summary>
    public string? Fault { get; internal set; }

    /// <summary>The file that counts, or null if it was never saved.</summary>
    public string? File => Files.Count == 0 ? null : Files[^1];

    /// <summary>Whether a job is working on it, so nothing else may start one.</summary>
    internal bool Busy;

    /// <summary>Set while its map is being taken apart. From then on only the file is whole.</summary>
    internal bool Emptying;

    /// <summary>Zones that somebody went to or came from since both were saved. Any two of them have each other.</summary>
    internal readonly HashSet<WGShard> Tied = new();

    /// <summary>The save it is part of now.</summary>
    internal WGJointSave? Joint;

    /// <summary>Set while its own job has it stand still and wait to be saved. Another zone's save may take it along then.</summary>
    internal bool Waiting;

    /// <summary>Set once it is saved with those it is tied to and can be deleted.</summary>
    internal bool Parted;

    /// <summary>When that is tried again, if it failed.</summary>
    internal TimeSpan PartAgain;

    /// <summary>The work being measured now.</summary>
    internal WGShardWork? Current;

    /// <summary>The last change of its row in the database.</summary>
    internal Task Listing = Task.CompletedTask;

    internal TimeSpan? EmptySince;

    /// <summary>Since when time has run in it without a save.</summary>
    internal TimeSpan? RunsSince;

    public override string ToString() => $"zone {Id.ToString()[..8]} ({Kind})";
}

/// <summary>The kinds of work on a zone that are measured apart.</summary>
public enum WGShardPhase : byte
{
    Make,
    Save,
    Load,
    Delete,
}

/// <summary>What a piece of work spread over ticks cost the server.</summary>
public sealed class WGShardWork
{
    /// <summary>Main-thread milliseconds in all.</summary>
    public double Ms { get; private set; }

    /// <summary>The most one tick had to wait for it.</summary>
    public double Longest { get; private set; }

    /// <summary>The same for the ticks in which memory wasn't being cleaned up, which stops everything whoever caused it.</summary>
    public double LongestOwn { get; private set; }

    /// <summary>In how many of its ticks memory was cleaned up.</summary>
    public int Collections { get; private set; }

    public int Ticks { get; private set; }

    /// <summary>Bytes of memory it asked for on the main thread.</summary>
    public long Bytes { get; private set; }

    internal void Add(double ms, bool collected, long bytes)
    {
        Ticks++;
        Ms += ms;
        Bytes += bytes;
        Longest = Math.Max(Longest, ms);
        if (collected)
            Collections++;
        else
            LongestOwn = Math.Max(LongestOwn, ms);
    }

    public override string ToString()
    {
        var collections = Collections > 0 ? $" ({LongestOwn:0.0} but for {Collections} in which memory was cleaned up)" : "";
        return $"{Ms:0} ms of work over {Ticks} ticks, longest {Longest:0.0} ms{collections}, {Bytes / (1024 * 1024)} MB asked for";
    }
}

/// <summary>Raised after a zone moved from one state to another. Its map exists while it is awake or blinking.</summary>
[ByRefEvent]
public readonly record struct WGShardStateChangedEvent(WGShard Shard, WGShardState Old);

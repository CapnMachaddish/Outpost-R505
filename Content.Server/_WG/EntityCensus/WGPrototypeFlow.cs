using Content.Server._WG.PerfProbe;

namespace Content.Server._WG.EntityCensus;

/// <summary>
/// How many entities of each prototype there are right now, kept by counting each one in and out, with what came and
/// went in the last whole minute.
/// </summary>
public sealed class WGPrototypeFlow
{
    private Dictionary<string, int> _spawned = new();
    private Dictionary<string, int> _deleted = new();

    /// <summary>Live entities by prototype.</summary>
    public Dictionary<string, int> Counts { get; } = new();

    /// <summary>The counts at each of the last few minutes.</summary>
    public WGCountHistory History { get; } = new();

    /// <summary>Made by prototype in the last whole minute.</summary>
    public Dictionary<string, int> MinuteSpawned { get; private set; } = new();

    /// <summary>Deleted by prototype in the last whole minute.</summary>
    public Dictionary<string, int> MinuteDeleted { get; private set; } = new();

    /// <summary>Everything made since the server started.</summary>
    public long Spawned { get; private set; }

    /// <summary>Everything deleted since the server started.</summary>
    public long Deleted { get; private set; }

    /// <summary>Counts one in.</summary>
    public void Made(string id)
    {
        Spawned++;
        Add(Counts, id, 1);
        Add(_spawned, id, 1);
    }

    /// <summary>Counts one out.</summary>
    public void Gone(string id)
    {
        Deleted++;
        Add(Counts, id, -1);
        Add(_deleted, id, 1);
    }

    /// <summary>Ends a minute.</summary>
    public void Mark()
    {
        History.Mark(Counts);
        (MinuteSpawned, _spawned) = (_spawned, MinuteSpawned);
        (MinuteDeleted, _deleted) = (_deleted, MinuteDeleted);
        _spawned.Clear();
        _deleted.Clear();
    }

    /// <summary>Forgets every entity, as when a round ends and none are left. The running totals carry on.</summary>
    public void Clear()
    {
        Counts.Clear();
        History.Clear();
        _spawned.Clear();
        _deleted.Clear();
        MinuteSpawned.Clear();
        MinuteDeleted.Clear();
    }

    private static void Add(Dictionary<string, int> counts, string id, int change)
    {
        var now = counts.GetValueOrDefault(id) + change;
        if (now == 0)
            counts.Remove(id);
        else
            counts[id] = now;
    }
}

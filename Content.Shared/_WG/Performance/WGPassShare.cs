namespace Content.Shared._WG.Performance;

/// <summary>
/// Hands out one pass's work in equal shares over the ticks after it starts, each item once, for a pass that must keep
/// its own timer. A per-entity job on a fixed period uses <see cref="WGTickBuckets"/> instead.
/// </summary>
public sealed class WGPassShare<T>
{
    private readonly List<T> _items = new();
    private readonly List<T> _share = new();
    private int _next;
    private int _perTick;

    /// <summary>Starts a pass over these items, due over this many ticks. Items the last pass never reached go first.</summary>
    public void Start(IEnumerable<T> items, int ticks)
    {
        ticks = Math.Max(1, ticks);
        _items.RemoveRange(0, _next);
        _items.AddRange(items);
        _next = 0;
        _perTick = (_items.Count + ticks - 1) / ticks;
    }

    /// <summary>This tick's share, empty once the pass is done. The list is reused by the next call; check for deleted entities.</summary>
    public List<T> Take()
    {
        _share.Clear();
        var end = Math.Min(_next + _perTick, _items.Count);
        while (_next < end)
        {
            _share.Add(_items[_next++]);
        }

        return _share;
    }
}

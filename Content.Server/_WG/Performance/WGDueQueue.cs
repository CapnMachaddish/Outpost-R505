namespace Content.Server._WG.Performance;

/// <summary>
/// Keeps components that each update on their own interval in a queue ordered by next update, so a tick visits only the
/// ones that are due instead of every one in the world.
/// </summary>
public sealed class WGDueQueue<T> where T : IComponent
{
    private readonly PriorityQueue<Entity<T>, TimeSpan> _queue = new();
    private readonly HashSet<T> _queued = new();
    private readonly List<Entity<T>> _due = new();
    private readonly Func<T, TimeSpan> _next;
    private readonly Action<T> _advance;

    /// <param name="next">Reads a component's next update.</param>
    /// <param name="advance">Moves a component's next update on by one interval.</param>
    public WGDueQueue(Func<T, TimeSpan> next, Action<T> advance)
    {
        _next = next;
        _advance = advance;
    }

    public bool Contains(T comp) => _queued.Contains(comp);

    /// <summary>
    /// Queues a component at its next update, unless it's queued already. Call it when the component is added, on map
    /// init and on unpause.
    /// </summary>
    public void Enqueue(Entity<T> ent)
    {
        if (_queued.Add(ent.Comp))
            _queue.Enqueue(ent, _next(ent.Comp));
    }

    /// <summary>
    /// The components whose update is due, each once, with their next update moved on and queued. The list is reused by
    /// the next call; handling one may remove another, so check their life stage.
    /// </summary>
    public List<Entity<T>> TakeDue(TimeSpan now, IEntityManager entMan)
    {
        _due.Clear();
        while (_queue.TryPeek(out var ent, out var at) && at <= now)
        {
            _queue.Dequeue();

            // Removed, replaced or deleted: drop it. A paused one is queued again when it unpauses.
            if (ent.Comp.LifeStage > ComponentLifeStage.Running || entMan.IsPaused(ent.Owner))
            {
                _queued.Remove(ent.Comp);
                continue;
            }

            // Pushed later since it was queued, by an unpause or map init.
            var next = _next(ent.Comp);
            if (next > now)
            {
                _queue.Enqueue(ent, next);
                continue;
            }

            _due.Add(ent);
        }

        foreach (var ent in _due)
        {
            _advance(ent.Comp);
            _queue.Enqueue(ent, _next(ent.Comp));
        }

        return _due;
    }
}

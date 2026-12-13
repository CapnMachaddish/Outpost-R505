using Content.Server.Body.Components;

namespace Content.Server.Body.Systems;

/// <summary>
/// Keeps stomachs in a queue ordered by <see cref="StomachComponent.NextUpdate"/>, so a tick visits only the ones that
/// are due instead of every stomach in the world.
/// </summary>
public sealed partial class StomachSystem
{
    private readonly PriorityQueue<Entity<StomachComponent>, TimeSpan> _wgQueue = new();
    private readonly HashSet<StomachComponent> _wgQueued = new();
    private readonly List<Entity<StomachComponent>> _wgDue = new();

    /// <summary>Whether this stomach is waiting in the queue.</summary>
    public bool WGIsQueued(StomachComponent comp) => _wgQueued.Contains(comp);

    /// <summary>Queues a stomach at its next update, unless it's queued already.</summary>
    private void WGEnqueue(Entity<StomachComponent> ent)
    {
        if (_wgQueued.Add(ent.Comp))
            _wgQueue.Enqueue(ent, ent.Comp.NextUpdate);
    }

    private void WGOnStartup(Entity<StomachComponent> ent, ref ComponentStartup args)
    {
        // Covers entities loaded already map-initialised, which get no MapInitEvent.
        WGEnqueue(ent);
    }

    /// <summary>
    /// The stomachs whose update is due, each once, with their next update moved on and queued. The list is reused by
    /// the next call.
    /// </summary>
    private List<Entity<StomachComponent>> WGTakeDue()
    {
        _wgDue.Clear();
        var now = _gameTiming.CurTime;
        while (_wgQueue.TryPeek(out var ent, out var at) && at <= now)
        {
            _wgQueue.Dequeue();

            // Removed, replaced or deleted: drop it. A paused one is queued again when it unpauses.
            if (ent.Comp.LifeStage > ComponentLifeStage.Running || Paused(ent.Owner))
            {
                _wgQueued.Remove(ent.Comp);
                continue;
            }

            // Pushed later since it was queued, by an unpause or map init.
            if (ent.Comp.NextUpdate > now)
            {
                _wgQueue.Enqueue(ent, ent.Comp.NextUpdate);
                continue;
            }

            _wgDue.Add(ent);
        }

        foreach (var ent in _wgDue)
        {
            ent.Comp.NextUpdate += ent.Comp.UpdateInterval;
            _wgQueue.Enqueue(ent, ent.Comp.NextUpdate);
        }

        return _wgDue;
    }
}

using Content.Server.Body.Components;

namespace Content.Server.Body.Systems;

/// <summary>
/// Keeps metabolizers in a queue ordered by <see cref="MetabolizerComponent.NextUpdate"/>, so a tick visits only the
/// ones that are due instead of every organ in the world.
/// </summary>
public sealed partial class MetabolizerSystem
{
    private readonly PriorityQueue<Entity<MetabolizerComponent>, TimeSpan> _wgQueue = new();
    private readonly HashSet<MetabolizerComponent> _wgQueued = new();

    /// <summary>Whether this metabolizer is waiting in the queue.</summary>
    public bool WGIsQueued(MetabolizerComponent comp) => _wgQueued.Contains(comp);

    /// <summary>Queues a metabolizer at its next update, unless it's queued already.</summary>
    private void WGEnqueue(Entity<MetabolizerComponent> ent)
    {
        if (_wgQueued.Add(ent.Comp))
            _wgQueue.Enqueue(ent, ent.Comp.NextUpdate);
    }

    private void WGOnStartup(Entity<MetabolizerComponent> ent, ref ComponentStartup args)
    {
        // Covers entities loaded already map-initialised, which get no MapInitEvent.
        WGEnqueue(ent);
    }

    /// <summary>
    /// Fills <paramref name="due"/> with the metabolizers whose update is due, each once. They stay queued at their
    /// current <see cref="MetabolizerComponent.NextUpdate"/> and are moved to the new one by
    /// <see cref="WGRequeue"/> once processed.
    /// </summary>
    private void WGCollectDue(List<(EntityUid Uid, MetabolizerComponent Component)> due)
    {
        var now = _gameTiming.CurTime;
        while (_wgQueue.TryPeek(out var ent, out var at) && at <= now)
        {
            _wgQueue.Dequeue();
            var comp = ent.Comp;

            // Removed, replaced or deleted: drop it. A paused one is queued again when it unpauses.
            if (comp.LifeStage > ComponentLifeStage.Running || Paused(ent.Owner))
            {
                _wgQueued.Remove(comp);
                continue;
            }

            // Pushed later since it was queued, by an unpause or map init.
            if (comp.NextUpdate > now)
            {
                _wgQueue.Enqueue(ent, comp.NextUpdate);
                continue;
            }

            due.Add((ent.Owner, comp));
        }
    }

    /// <summary>Queues the processed metabolizers again at their new update times.</summary>
    private void WGRequeue(List<(EntityUid Uid, MetabolizerComponent Component)> processed)
    {
        foreach (var (uid, comp) in processed)
        {
            if (comp.LifeStage > ComponentLifeStage.Running)
            {
                _wgQueued.Remove(comp);
                continue;
            }

            _wgQueue.Enqueue((uid, comp), comp.NextUpdate);
        }
    }
}

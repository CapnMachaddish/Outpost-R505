namespace Content.Server._Mono.Cleanup;

/// <summary>The walk at the start of a pass that queues what the pass checks.</summary>
public abstract partial class BaseCleanupSystem<TComp>
{
    /// <summary>Whether the walk is under way; the queue is not checked until it is done.</summary>
    private bool _wgWalking;
    private int _wgWalkTicks;
    private double _wgWalkMs;

    /// <summary>Readies a new walk.</summary>
    protected virtual void WGBeginWalk()
    {
    }

    /// <summary>Queues entities to check. True once all are queued. Unless a system does better it is one walk of them all.</summary>
    protected virtual bool WGStepWalk(Queue<EntityUid> queue)
    {
        var query = EntityQueryEnumerator<TComp>();
        while (query.MoveNext(out var uid, out _))
        {
            queue.Enqueue(uid);
        }

        return true;
    }
}

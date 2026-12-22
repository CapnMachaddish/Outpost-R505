namespace Content.Server._Mono.Cleanup;

/// <summary>How a cleanup system deletes what it picked.</summary>
public abstract partial class BaseCleanupSystem<TComp>
{
    /// <summary>Deletes an entity cleanup picked. Queued for the end of the tick unless a system does better.</summary>
    protected virtual void WGDelete(EntityUid uid)
    {
        QueueDel(uid);
    }

    /// <summary>Whether <c>mono.cleanup.log</c> writes a line for each entity this system deletes, not only their count.</summary>
    protected virtual bool WGLogsEach => true;
}

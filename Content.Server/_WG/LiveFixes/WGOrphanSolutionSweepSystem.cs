using Content.Shared.Chemistry.Components.SolutionManager;
using Robust.Shared.Timing;

namespace Content.Server._WG.LiveFixes;

/// <summary>
/// Once a minute, deletes solution entities whose owner is gone. A solution is deleted with its owner while it sits in
/// the owner's container; one taken out of it outlives the owner, and every state sent for it then fails to resolve the
/// owner (one such entity logged 86 errors in an evening).
/// </summary>
public sealed partial class WGOrphanSolutionSweepSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private TimeSpan _next;
    private readonly List<EntityUid> _orphans = new();

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        Sweep();
    }

    /// <summary>Deletes every solution entity whose owner is deleted; returns how many.</summary>
    public int Sweep()
    {
        _orphans.Clear();
        var query = AllEntityQuery<ContainedSolutionComponent>();
        while (query.MoveNext(out var uid, out var solution))
        {
            if (TerminatingOrDeleted(solution.Container))
                _orphans.Add(uid);
        }

        foreach (var uid in _orphans)
        {
            QueueDel(uid);
        }

        if (_orphans.Count > 0)
            Log.Info($"Deleted {_orphans.Count} solution entities whose owner was gone.");

        return _orphans.Count;
    }
}

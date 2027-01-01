using Content.Server._WG.Performance;
using Content.Server.Body.Components;

namespace Content.Server.Body.Systems;

/// <summary>Takes bloodstreams off a queue as they come due instead of walking every one each tick.</summary>
public sealed partial class BloodstreamSystem
{
    private readonly WGDueQueue<BloodstreamComponent> _wgQueue = new(comp => comp.NextUpdate, comp => comp.NextUpdate += comp.UpdateInterval);

    /// <summary>Whether this component is waiting in the queue.</summary>
    public bool WGIsQueued(BloodstreamComponent comp) => _wgQueue.Contains(comp);
}

// WOLFGATE(Xenoarch) START: wizden's xenoarch rework
using Content.Shared._WG.Performance;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Network;

namespace Content.Shared.Xenoarchaeology.Artifact.XAT;

/// <summary>
/// Base type for xeno artifact trigger systems, that are relied on updating loop.
/// </summary>
/// <typeparam name="T">Type of XAT component that system will work with.</typeparam>
public abstract class BaseQueryUpdateXATSystem<T> : BaseXATSystem<T> where T : Component
{
    [Dependency] private readonly INetManager _net = default!;

    protected EntityQuery<XenoArtifactComponent> _xenoArtifactQuery;

    /// <summary>Ticks between the server's checks of a node, spread so they don't all land on one tick.</summary>
    protected virtual int CheckPeriod => 10;

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();

        _xenoArtifactQuery = GetEntityQuery<XenoArtifactComponent>();
    }

    /// <inheritdoc />
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // TODO: add a way to defer triggering artifacts to the end of the Update loop

        var period = _net.IsServer ? CheckPeriod : 1;
        var query = EntityQueryEnumerator<T, XenoArtifactNodeComponent>();
        while (query.MoveNext(out var uid, out var comp, out var node))
        {
            if (!WGTickSpread.Due(uid, Timing.CurTick, period))
                continue;

            if (node.Attached == null)
                continue;

            var artifact = _xenoArtifactQuery.Get(node.Attached.Value);

            if (!CanTrigger(artifact, (uid, node)))
                continue;

            UpdateXAT(artifact, (uid, comp, node), frameTime);
        }
    }

    /// <summary>
    /// Handles update logic that is related to trigger component.
    /// </summary>
    protected abstract void UpdateXAT(
        Entity<XenoArtifactComponent> artifact,
        Entity<T, XenoArtifactNodeComponent> node,
        float frameTime
    );
}
// WOLFGATE END

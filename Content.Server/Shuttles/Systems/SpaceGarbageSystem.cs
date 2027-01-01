using Content.Server.Shuttles.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;

namespace Content.Server.Shuttles.Systems;

/// <summary>
///     Deletes anything with <see cref="SpaceGarbageComponent"/> that has a cross-grid collision with a static body.
/// </summary>
public sealed class SpaceGarbageSystem : EntitySystem
{
    private EntityQuery<TransformComponent> _xformQuery;

    public override void Initialize()
    {
        base.Initialize();
        _xformQuery = GetEntityQuery<TransformComponent>();
        SubscribeLocalEvent<SpaceGarbageComponent, StartCollideEvent>(OnCollide);
    }

    private void OnCollide(EntityUid uid, SpaceGarbageComponent component, ref StartCollideEvent args)
    {
        if (args.OtherBody.BodyType != BodyType.Static)
            return;

        // WOLFGATE(LiveFixes) START: an earlier handler of the same collision may have deleted either one
        // var ourXform = _xformQuery.GetComponent(uid);
        // var otherXform = _xformQuery.GetComponent(args.OtherEntity);
        if (!_xformQuery.TryGetComponent(uid, out var ourXform) ||
            !_xformQuery.TryGetComponent(args.OtherEntity, out var otherXform))
            return;
        // WOLFGATE END

        if (ourXform.GridUid == otherXform.GridUid)
            return;

        // WOLFGATE: only garbage adrift in space; food crossing between docked grids touched the other airlock and vanished
        if (ourXform.GridUid != null)
            return;

        QueueDel(uid);
    }
}

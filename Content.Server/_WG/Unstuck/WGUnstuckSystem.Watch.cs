using System.Numerics;
using Content.Shared._WG.Unstuck;
using Content.Shared.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Unstuck;

public sealed partial class WGUnstuckSystem
{
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How long after freeing someone without asking before it is tried again.</summary>
    private static readonly TimeSpan FreeCooldown = TimeSpan.FromSeconds(30);

    /// <summary>How near a grid must be, in metres, for a player in space to be noted as outside it.</summary>
    private const float OutsideRange = 32f;

    /// <summary>How small a circle at a body's middle must be inside something for it to count as stuck for good.</summary>
    private const float MiddleRadius = 0.02f;

    [Dependency] private IConfigurationManager _cfg = default!;

    private TimeSpan _nextWatch;

    /// <summary>
    /// Notes where each player is while they aren't stuck, and frees one whose middle has been inside something solid for
    /// a few seconds: the solver can push a body out of the edge of a wall, but not out of the middle of a row of them.
    /// </summary>
    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextWatch)
            return;

        WatchPlayers();
    }

    /// <summary>Looks at every player now, and not again until physics has had time to notice what they are in.</summary>
    public void WatchPlayers()
    {
        _nextWatch = _timing.CurTime + WatchInterval;
        var auto = _cfg.GetCVar(WGUnstuckCVars.AutoSeconds);
        _watched.Clear();
        var query = EntityQueryEnumerator<ActorComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var body, out var xform))
        {
            if (!HasComp<GhostComponent>(uid) && body.CanCollide && xform.MapID != MapId.Nullspace
                && !_container.IsEntityInContainer(uid) && !_buckle.IsBuckled(uid))
                _watched.Add((uid, xform));
        }

        foreach (var (uid, xform) in _watched)
        {
            Watch(uid, xform, auto);
        }
    }

    private void Watch(EntityUid uid, TransformComponent xform, float auto)
    {
        var spot = EnsureComp<WGClearSpotComponent>(uid);
        if (!TouchesStructure(uid)
            || !TryGetFrame(uid, xform, out var frame)
            || FindSolid(frame, xform.MapID, _transform.GetWorldPosition(xform), frame.Radius - EmbedDepth) == null)
        {
            if (spot.Unsure.Map != null)
                (spot.Clear, spot.Unsure) = (spot.Unsure, spot.Clear);

            Remember(spot.Unsure, xform);
            spot.StuckSince = null;
            return;
        }

        spot.Unsure.Map = null;

        if (FindSolid(frame, xform.MapID, _transform.GetWorldPosition(xform), MiddleRadius) == null)
        {
            spot.StuckSince = null;
            return;
        }

        var now = _timing.CurTime;
        spot.StuckSince ??= now;
        if (auto <= 0f || now - spot.StuckSince < TimeSpan.FromSeconds(auto) || now < spot.NextFree)
            return;

        spot.NextFree = now + FreeCooldown;
        if (TryUnstuck(uid, out var message, "was freed without asking"))
            _popup.PopupEntity(message, uid, uid);
    }

    /// <summary>
    /// Whether the body is against any structure at all, which most aren't: cheap, unlike looking for what it is in. One
    /// asleep counts too, whose contacts aren't kept up.
    /// </summary>
    private bool TouchesStructure(EntityUid uid)
    {
        var contacts = _physics.GetContacts(uid);
        while (contacts.MoveNext(out var contact))
        {
            if (contact.Hard && contact.OtherBody(uid).BodyType == BodyType.Static)
                return true;
        }

        return false;
    }

    private void Remember(WGClearSpot spot, TransformComponent xform)
    {
        var spots = spot.Spots;
        spots.Clear();
        var world = _transform.GetWorldPosition(xform);
        spot.Map = xform.MapUid;
        spot.Space = xform.GridUid == null;
        if (xform.GridUid is { } grid)
        {
            spots[grid] = Vector2.Transform(world, _transform.GetInvWorldMatrix(grid));
            return;
        }

        _nearGrids.Clear();
        _map.FindGridsIntersecting(xform.MapID, Box2.CenteredAround(world, new Vector2(OutsideRange * 2)), ref _nearGrids,
            approx: true, includeMap: false);
        foreach (var near in _nearGrids)
        {
            spots[near.Owner] = Vector2.Transform(world, _transform.GetInvWorldMatrix(near.Owner));
        }
    }
}

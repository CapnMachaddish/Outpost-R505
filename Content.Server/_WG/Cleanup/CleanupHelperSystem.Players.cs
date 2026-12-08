using System.Numerics;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Cleanup;

/// <summary>Player protection from a position snapshot taken once a tick, instead of a spatial lookup per candidate.</summary>
public sealed partial class CleanupHelperSystem
{
    [Dependency] private IGameTiming _timing = default!;

    private List<MapCoordinates> _wgPlayers = new();
    private GameTick _wgPlayersTick = GameTick.Zero;

    private EntityQuery<MindContainerComponent> _wgContainerQuery;
    private EntityQuery<TransformComponent> _wgXformQuery;

    /// <summary>Distance to the nearest player-bound entity on the same map, or infinity if there is none.</summary>
    public float WGNearestPlayerDistance(EntityCoordinates coord)
    {
        var mapPos = _transform.ToMapCoordinates(coord, logError: false);
        if (mapPos.MapId == MapId.Nullspace)
            return float.PositiveInfinity;

        WGRefreshPlayers();

        var bestSquared = float.PositiveInfinity;
        foreach (var player in _wgPlayers)
        {
            if (player.MapId != mapPos.MapId)
                continue;

            var squared = Vector2.DistanceSquared(player.Position, mapPos.Position);
            if (squared < bestSquared)
                bestSquared = squared;
        }

        return MathF.Sqrt(bestSquared);
    }

    /// <summary>
    /// Rebuilds the snapshot on the first check of a tick, with the same player test the lookup used. Nobody moves
    /// within a tick, so every check sees players where they are now.
    /// </summary>
    private void WGRefreshPlayers()
    {
        var now = _timing.CurTick;
        if (now == _wgPlayersTick)
            return;

        _wgPlayersTick = now;
        _wgPlayers.Clear();

        // Walks the minds, a few hundred, to the bodies they own, not every mob's empty mind container. A mind's
        // owned entity and that entity's container point at each other, so this finds the same bodies. All, not just
        // unpaused: the lookup this replaced found paused players too.
        var query = AllEntityQuery<MindComponent>();
        while (query.MoveNext(out _, out var mind))
        {
            if (mind.OwnedEntity is not { } body
                || _ghostQuery.HasComp(body)
                || !_wgContainerQuery.TryComp(body, out var container)
                || !container.HasMind
                || !_wgXformQuery.TryComp(body, out var xform))
                continue;

            var pos = _transform.GetMapCoordinates(body, xform);
            if (pos.MapId != MapId.Nullspace)
                _wgPlayers.Add(pos);
        }
    }
}

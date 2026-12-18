using System.Numerics;
using Content.Server._WG.MappingTools;
using Content.Shared._WG.MappingMode;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Placement;
using Robust.Shared.Player;

namespace Content.Server._WG.MappingMode;

/// <summary>
/// Keeps every grid on a session's levels on whole world tiles at a right angle, so levels line up, and sends tiles
/// laid off every grid onto the nearest grid unless the mapper asked for a new one.
/// </summary>
public sealed partial class WGMappingModeSystem
{
    /// <summary>Mappers whose next tiles off every grid start a new grid.</summary>
    private readonly HashSet<NetUserId> _newGridNext = new();

    private void InitializeWorldGrid()
    {
        SubscribeNetworkEvent<WGMappingNewGridRequest>(OnNewGridRequest);
        SubscribeLocalEvent<WGMappingNewGridTargetEvent>(OnNewGridTarget);
    }

    /// <summary>Snaps any grid on a session level that sits off whole tiles, whatever put it there.</summary>
    private void UpdateWorldGrid()
    {
        foreach (var (map, entry) in _registry)
        {
            if (entry.Kind != WGMappingMapKind.Session || TerminatingOrDeleted(map))
                continue;

            var children = Transform(map).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (HasComp<MapGridComponent>(child) && !TerminatingOrDeleted(child) && !IsAligned(child))
                    SnapGrid(child);
            }
        }
    }

    /// <summary>Moves a grid onto whole tiles and the nearest right angle.</summary>
    public void SnapGrid(EntityUid grid)
    {
        var (position, rotation) = SnappedPose(grid);
        _transform.SetLocalPositionRotation(grid, position, rotation);
    }

    /// <summary>
    /// The grid tiles laid at a point off every grid join: the nearest grid on the map, or null when it has none or
    /// the mapper asked for a new grid, which uses up that request.
    /// </summary>
    public EntityUid? NewGridTarget(ICommonSession player, EntityUid map, Vector2 point)
    {
        if (_newGridNext.Remove(player.UserId))
        {
            RaiseNetworkEvent(new WGMappingNewGridStateEvent(false), player);
            return null;
        }

        EntityUid? nearest = null;
        var best = float.MaxValue;
        var children = Transform(map).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!TryComp<MapGridComponent>(child, out var grid) || TerminatingOrDeleted(child))
                continue;

            var bounds = _transform.GetWorldMatrix(child).TransformBox(grid.LocalAABB);
            var closest = Vector2.Clamp(point, bounds.BottomLeft, bounds.TopRight);
            var distance = Vector2.DistanceSquared(point, closest);
            if (distance >= best)
                continue;

            best = distance;
            nearest = child;
        }

        return nearest;
    }

    /// <summary>
    /// Where an engine tile placement off every grid goes: onto the nearest grid, or onto the middle of a whole world
    /// tile so the engine's new grid starts on whole tiles. Once a request starts a new grid on a map, its other tiles
    /// there join it; <paramref name="newGridMaps"/> holds those maps for the request.
    /// </summary>
    private EntityCoordinates RouteOffGridTile(ICommonSession player, EntityUid map, MapCoordinates mapCoords, HashSet<EntityUid> newGridMaps)
    {
        var cell = new Vector2(MathF.Floor(mapCoords.X) + 0.5f, MathF.Floor(mapCoords.Y) + 0.5f);
        if (!newGridMaps.Contains(map) && NewGridTarget(player, map, cell) is { } grid)
        {
            var local = Vector2.Transform(cell, _transform.GetInvWorldMatrix(grid));
            return new EntityCoordinates(grid, local);
        }

        newGridMaps.Add(map);
        return new EntityCoordinates(map, cell);
    }

    /// <summary>
    /// Sends an admin's tiles off every grid on a session map onto the nearest grid, as mappers' placements are;
    /// admins skip the placement gate, so without this they start a grid of their own.
    /// </summary>
    public void RouteAdminPlacement(ICommonSession player, RequestPlaceTilesEvent ev)
    {
        if (!Enabled || ev.TileType == 0)
            return;

        var newGridMaps = new HashSet<EntityUid>();
        for (var i = 0; i < ev.Coordinates.Count; i++)
        {
            var coords = GetCoordinates(ev.Coordinates[i]);
            if (!coords.IsValid(EntityManager) || HasComp<MapGridComponent>(coords.EntityId) ||
                _transform.GetMap(coords) is not { } map || !TryGetSessionOfMap(map, out _))
            {
                continue;
            }

            var mapCoords = _transform.ToMapCoordinates(coords);
            if (!_map.TryFindGridAt(mapCoords, out _, out _))
                ev.Coordinates[i] = GetNetCoordinates(RouteOffGridTile(player, map, mapCoords, newGridMaps));
        }
    }

    private void OnNewGridTarget(WGMappingNewGridTargetEvent ev)
    {
        if (!Enabled || !TryGetPresent(ev.Session, out var session) || !IsSessionMap(ev.Map, session))
            return;

        ev.Grid = NewGridTarget(ev.Session, ev.Map, ev.Point);
    }

    private void OnNewGridRequest(WGMappingNewGridRequest ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        if (!Enabled || !TryGetPresent(player, out _))
            return;

        if (ev.Enabled)
            _newGridNext.Add(player.UserId);
        else
            _newGridNext.Remove(player.UserId);

        RaiseNetworkEvent(new WGMappingNewGridStateEvent(ev.Enabled), player);
    }
}

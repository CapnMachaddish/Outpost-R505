using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

public sealed partial class NumobSystem
{
    /// <summary>
    /// Anchors a point a mob remembers to the grid under it, else to its map, so it moves and turns with that ship.
    /// Nullspace or an unknown map gives invalid coordinates.
    /// </summary>
    public EntityCoordinates Anchor(MapCoordinates point)
    {
        if (point.MapId == MapId.Nullspace)
            return EntityCoordinates.Invalid;

        if (_map.TryFindGridAt(point, out var grid, out _))
            return _transform.ToCoordinates(grid, point);

        return _map.TryGetMap(point.MapId, out var map)
            ? _transform.ToCoordinates(map.Value, point)
            : EntityCoordinates.Invalid;
    }

    /// <summary>Anchors where an entity stands: to the grid it is on, with no search for a grid at the point.</summary>
    public EntityCoordinates Anchor(EntityUid entity, MapCoordinates point)
    {
        var xform = Transform(entity);
        return xform.GridUid is { } grid && xform.MapID == point.MapId
            ? _transform.ToCoordinates(grid, point)
            : Anchor(point);
    }

    /// <summary>A remembered point in world terms, or nullspace once the grid or map it was anchored to is gone.</summary>
    public MapCoordinates ToMap(EntityCoordinates point)
    {
        return point.IsValid(EntityManager) ? _transform.ToMapCoordinates(point, false) : MapCoordinates.Nullspace;
    }

    /// <summary>Turns a world direction into the frame of the anchored point's parent, so it turns with the ship.</summary>
    public Vector2 AnchorDirection(EntityCoordinates frame, Vector2 direction)
    {
        return frame.IsValid(EntityManager)
            ? (-_transform.GetWorldRotation(frame.EntityId)).RotateVec(direction)
            : direction;
    }

    /// <summary>Turns a direction stored with <see cref="AnchorDirection"/> back into world terms.</summary>
    public Vector2 ToWorldDirection(EntityCoordinates frame, Vector2 direction)
    {
        return frame.IsValid(EntityManager)
            ? _transform.GetWorldRotation(frame.EntityId).RotateVec(direction)
            : direction;
    }
}

using Content.Server.Pointing.Components;

namespace Content.Server.Pointing.EntitySystems;

internal sealed partial class PointingSystem
{
    /// <summary>Puts a pointing arrow on something as if a body pointed at it, and tells nobody.</summary>
    public void WgArrow(EntityUid from, EntityUid at)
    {
        var arrow = SpawnAtPosition("PointingArrow", Transform(at).Coordinates);
        if (!TryComp<PointingArrowComponent>(arrow, out var pointing))
            return;

        pointing.StartPosition = _transform.ToCoordinates((arrow, Transform(arrow)), _transform.GetMapCoordinates(from)).Position;
        pointing.EndTime = _gameTiming.CurTime + PointDuration;
        Dirty(arrow, pointing);
    }
}

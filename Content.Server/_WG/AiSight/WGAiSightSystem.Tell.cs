using System.Numerics;
using Content.Shared._Rat.Overwatch;
using Content.Shared.Wall;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AiSight;

/// <summary>The one eye nearest to where an AI looks glows, so people learn to see where the ship is looking.</summary>
public sealed partial class WGAiSightSystem
{
    private static readonly EntProtoId GlowId = "WGAiTell";

    /// <summary>How far from its view an eye still glows, in tiles.</summary>
    private const float GlowReach = 6f;

    private void UpdateTell(ShipSight ship, EntityUid ai, Viewer viewer)
    {
        // While it watches a body camera, the AI looks through none of the ship's eyes.
        var eye = _tellOn && !HasComp<RatOverwatchWatchingComponent>(ai) && TryGetView(ship, ai, out var view)
            ? NearestEye(ship, view, viewer.GlowsAt)
            : null;
        if (eye is not { } at)
        {
            if (viewer.Glow is { } old)
                QueueDel(old);

            viewer.Glow = null;
            viewer.GlowsAt = null;
            return;
        }

        // The place is compared each time, as the eye can move and a ship that splits can take the glow along.
        var lit = viewer.Glow is { } glow && !TerminatingOrDeleted(glow);
        var place = new EntityCoordinates(ship.Ship, GlowPlace(ship, at));
        viewer.GlowsAt = at;
        if (!lit)
            viewer.Glow = SpawnAttachedTo(GlowId, place);
        else if (Transform(viewer.Glow!.Value).Coordinates != place)
            _transform.SetCoordinates(viewer.Glow!.Value, place);
    }

    /// <summary>The open eye nearest to a view. One that has left the ship since it was last looked at is shut.</summary>
    private EntityUid? NearestEye(ShipSight ship, Vector2 view, EntityUid? keep)
    {
        while (ship.Map.Nearest(view, GlowReach, keep) is { } eye)
        {
            if (IsAboard(ship, eye))
                return eye;

            ship.Map.RemoveEye(eye);
        }

        return null;
    }

    /// <summary>In the middle of an eye, or in front of one on a wall.</summary>
    private Vector2 GlowPlace(ShipSight ship, EntityUid at)
    {
        var xform = Transform(at);
        var place = xform.ParentUid == ship.Ship
            ? xform.LocalPosition
            : _transform.WithEntityId(xform.Coordinates, ship.Ship).Position;
        if (!HasComp<WallMountComponent>(at))
            return place;

        var front = xform.LocalRotation.GetCardinalDir().ToIntVec();
        return place + new Vector2(front.X, front.Y) * WallOffset;
    }
}

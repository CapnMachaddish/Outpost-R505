using System.Numerics;
using Content.Shared._WG.Barricades;
using Content.Shared._WG.Wolfmed.Autodoc;
using Robust.Shared.Collections;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Dynamics;

namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    /// <summary>Whether a climbable thing turns every climber away: it is topped with barbed wire, or is an autodoc.</summary>
    private bool WgRefusesClimbers(EntityUid uid)
    {
        return TryComp<BarbedComponent>(uid, out var barbed) && barbed.IsBarbed || HasComp<AutodocComponent>(uid);
    }

    /// <summary>Whether something covers a point of the navmesh and can't be climbed over there.</summary>
    private bool WgBarsClimb(EntityUid uid, TransformComponent xform, ValueList<Fixture> fixtures, Vector2 localPos)
    {
        if (_climbableQuery.HasComponent(uid) && !WgRefusesClimbers(uid))
            return false;

        foreach (var fixture in fixtures)
        {
            if (WgThinFixtureBlocks(fixture, localPos)
                || _fixtures.TestPoint(fixture.Shape, new Transform(xform.LocalPosition, xform.LocalRotation), localPos))
                return true;
        }

        return false;
    }

    /// <summary>Has the navmesh read the ground round an entity again, after a change that moved nothing.</summary>
    public void WgReread(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is { } grid)
            DirtyChunk(grid, xform.Coordinates);
    }
}

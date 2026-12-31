using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.NPC;
using Robust.Shared.Map.Components;
using Robust.Shared.Spawners;

namespace Content.Server.NPC.Pathfinding;

public sealed partial class PathfindingSystem
{
    /*
     * Code that is common to all pathfinding methods.
     */

    /// <summary>
    /// Maximum amount of nodes we're allowed to expand.
    /// </summary>
    private const int NodeLimit = 512;

    // WOLFGATE(Performance) START: entries also carry their cost
    // private sealed class PathComparer : IComparer<ValueTuple<float, PathPoly>>
    private sealed class PathComparer : IComparer<(float, PathPoly, float)>
    {
        // public int Compare((float, PathPoly) x, (float, PathPoly) y)
        public int Compare((float, PathPoly, float) x, (float, PathPoly, float) y)
        // WOLFGATE END
        {
            return y.Item1.CompareTo(x.Item1);
        }
    }

    private static readonly PathComparer PathPolyComparer = new();

    private List<PathPoly> ReconstructPath(Dictionary<PathPoly, PathPoly> path, PathPoly currentNodeRef)
    {
        var running = new List<PathPoly> { currentNodeRef };
        while (path.ContainsKey(currentNodeRef))
        {
            var previousCurrent = currentNodeRef;
            currentNodeRef = path[currentNodeRef];
            path.Remove(previousCurrent);
            running.Add(currentNodeRef);
        }

        running.Reverse();
        return running;
    }

    private float GetTileCost(PathRequest request, PathPoly start, PathPoly end)
    {
        var modifier = 1f;

        // TODO
        if ((end.Data.Flags & PathfindingBreadcrumbFlag.Space) != 0x0)
        {
            // WOLFGATE(Numob) START: a mob that moves in space crosses open space, dearer than floor
            if ((request.Flags & PathFlags.Space) != 0x0)
                modifier += WgSpaceCost;
            else
            // WOLFGATE END
            return 0f;
        }

        // WOLFGATE(Numob) START: opt-in paths pay extra for a hazard, a tile where allies died and crowded ground
        if ((request.Flags & PathFlags.AvoidHazards) != 0x0)
        {
            if ((end.Data.Flags & PathfindingBreadcrumbFlag.Hazard) != 0x0)
                modifier += WgHazardCost;

            modifier += WgTileCost(end);
        }
        // WOLFGATE END

        if ((request.CollisionLayer & end.Data.CollisionMask) != 0x0 ||
            (request.CollisionMask & end.Data.CollisionLayer) != 0x0)
        {
            // WOLFGATE(Numob) START: a shut blast door is a wall to paths that know it
            if ((end.Data.Flags & PathfindingBreadcrumbFlag.Sealed) != 0x0 && (request.Flags & PathFlags.SealedDoors) != 0x0)
                return 0f;
            // WOLFGATE END

            var isDoor = (end.Data.Flags & PathfindingBreadcrumbFlag.Door) != 0x0;
            var isAccess = (end.Data.Flags & PathfindingBreadcrumbFlag.Access) != 0x0;
            var isClimb = (end.Data.Flags & PathfindingBreadcrumbFlag.Climb) != 0x0;

            // TODO: Handling power + door prying
            // Door we should be able to open
            // WOLFGATE(Numob) START: access-aware NPCs may plan through readers and check permission at the door.
            // if (isDoor && !isAccess && (request.Flags & PathFlags.Interact) != 0x0)
            if (isDoor && (!isAccess || (request.Flags & PathFlags.Access) != 0x0)
                && (request.Flags & PathFlags.Interact) != 0x0)
            // WOLFGATE END
            {
                modifier += 0.5f;
            }
            // Door we can force open one way or another
            else if (isDoor && isAccess && (request.Flags & PathFlags.Prying) != 0x0)
            {
                modifier += 10f;
            }
            // WOLFGATE(Numob) START: a loose crate costs a shove, so shoving NPCs go round it when they can.
            else if ((end.Data.Flags & PathfindingBreadcrumbFlag.Movable) != 0x0 && (request.Flags & PathFlags.Shoving) != 0x0)
            {
                modifier += 4f;
            }
            // WOLFGATE END
            // WOLFGATE(NpcNav) START: an NPC that can do both climbs what it can, so it pays for the climb
            // else if ((request.Flags & PathFlags.Smashing) != 0x0 && end.Data.Damage > 0f)
            else if ((request.Flags & PathFlags.Smashing) != 0x0 && end.Data.Damage > 0f
                && !(isClimb && (request.Flags & PathFlags.Climbing) != 0x0))
            // WOLFGATE END
            {
                modifier += 10f + end.Data.Damage / 100f;
            }
            else if (isClimb && (request.Flags & PathFlags.Climbing) != 0x0)
            {
                modifier += 0.5f;
            }
            else
            {
                return 0f;
            }
        }

        return modifier * OctileDistance(end, start);
    }

    #region Simplifier

    public List<PathPoly> Simplify(List<PathPoly> vertices, float tolerance = 0)
    {
        // TODO: Needs more work
        if (vertices.Count <= 3)
            return vertices;

        var simplified = new List<PathPoly>();

        for (var i = 0; i < vertices.Count; i++)
        {
            // No wraparound for negative sooooo
            var prev = vertices[i == 0 ? vertices.Count - 1 : i - 1];
            var current = vertices[i];
            var next = vertices[(i + 1) % vertices.Count];

            var prevData = prev.Data;
            var currentData = current.Data;
            var nextData = next.Data;

            // If they collinear, continue
            if (i != 0 && i != vertices.Count - 1 &&
                prevData.Equals(currentData) &&
                currentData.Equals(nextData) &&
                IsCollinear(prev, current, next, tolerance))
            {
                continue;
            }

            simplified.Add(current);
        }

        // Farseer didn't seem to handle straight lines and nuked all points
        if (simplified.Count == 0)
        {
            simplified.Add(vertices[0]);
            simplified.Add(vertices[^1]);
        }

        // Check LOS and cut out more nodes
        // TODO: Grid cast
        // https://github.com/recastnavigation/recastnavigation/blob/c5cbd53024c8a9d8d097a4371215e3342d2fdc87/Detour/Source/DetourNavMeshQuery.cpp#L2455
        // Essentially you just do a raycast but a specialised version.

        return simplified;
    }

    private bool IsCollinear(PathPoly prev, PathPoly current, PathPoly next, float tolerance)
    {
        return FloatInRange(Area(prev, current, next), -tolerance, tolerance);
    }

    private float Area(PathPoly a, PathPoly b, PathPoly c)
    {
        var (ax, ay) = a.Box.Center;
        var (bx, by) = b.Box.Center;
        var (cx, cy) = c.Box.Center;

        return ax * (by - cy) + bx * (cy - ay) + cx * (ay - by);
    }

    private bool FloatInRange(float value, float min, float max)
    {
        return (value >= min && value <= max);
    }

    #endregion
}

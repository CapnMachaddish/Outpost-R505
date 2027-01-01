using Content.Server.NPC.Pathfinding;

namespace Content.Server.NPC.Systems;

public sealed partial class NPCSteeringSystem
{
    /// <summary>The last polygon of a path that has one, read without making an enumerator on the heap.</summary>
    private static PathPoly WgLastNode(Queue<PathPoly> path)
    {
        var last = path.Peek();
        foreach (var node in path)
        {
            last = node;
        }

        return last;
    }
}

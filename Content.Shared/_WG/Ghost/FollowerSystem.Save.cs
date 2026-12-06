using Content.Shared.Follower.Components;

namespace Content.Shared.Follower;

public sealed partial class FollowerSystem
{
    /// <summary>
    /// Whether a follower, or the entity it follows, sits inside one of the entities being saved. Only those followers
    /// have to let go before a save; an orbit elsewhere on the map is left alone.
    /// </summary>
    private bool WGInSavedTree(EntityUid follower, FollowerComponent comp, HashSet<EntityUid> saved)
    {
        return WGUnder(follower, saved) || WGUnder(comp.Following, saved);
    }

    /// <summary>Whether an entity is one of <paramref name="roots"/> or a descendant of one.</summary>
    private bool WGUnder(EntityUid uid, HashSet<EntityUid> roots)
    {
        var current = uid;
        while (current.IsValid())
        {
            if (roots.Contains(current))
                return true;

            if (!TryComp(current, out TransformComponent? xform))
                return false;

            current = xform.ParentUid;
        }

        return false;
    }
}

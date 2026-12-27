using Content.Server.Destructible;
using Content.Shared.Damage;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>Keeps a list of what on each listened hull can be damaged, so a sweep doesn't look up every cable and lamp.</summary>
public sealed partial class ShipStatusSystem
{
    /// <summary>How long a hull's list is used before it is made again, while nothing has come aboard or gone.</summary>
    private static readonly TimeSpan PartsLifetime = TimeSpan.FromSeconds(5);

    private readonly Dictionary<EntityUid, HullParts> _gridParts = new();

    /// <summary>Something on a hull that can be damaged, and whether it is part of the hull itself.</summary>
    private readonly record struct HullPart(EntityUid Uid, DestructibleComponent Destructible, DamageableComponent Damageable,
        TransformComponent Xform, bool Hull);

    private sealed class HullParts
    {
        public TimeSpan Listed;

        /// <summary>Set when something on the grid was bolted down or came loose since it was listed.</summary>
        public bool Stale;

        /// <summary>How many things were on the grid when it was listed.</summary>
        public int Children;

        public readonly List<HullPart> Parts = new();
    }

    /// <summary>
    /// The parts of a grid that can be damaged. Listed again when asked to, when the number of things on the grid has
    /// changed, when a part is gone or something was bolted down, or when the list is old.
    /// </summary>
    private List<HullPart> PartsOf(EntityUid grid, TransformComponent gridXform, bool relist)
    {
        if (!_gridParts.TryGetValue(grid, out var known))
            _gridParts[grid] = known = new HullParts();
        else if (!relist && !known.Stale && known.Children == gridXform.ChildCount && _timing.CurTime - known.Listed < PartsLifetime
                 && !AnyGone(known.Parts))
            return known.Parts;

        known.Stale = false;
        known.Listed = _timing.CurTime;
        known.Children = gridXform.ChildCount;
        known.Parts.Clear();

        var destructibles = GetEntityQuery<DestructibleComponent>();
        var damageables = GetEntityQuery<DamageableComponent>();
        var xforms = GetEntityQuery<TransformComponent>();
        var children = gridXform.ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (destructibles.TryGetComponent(uid, out var destructible)
                && damageables.TryGetComponent(uid, out var damageable)
                && xforms.TryGetComponent(uid, out var xform)
                && xform.Anchored)
                known.Parts.Add(new HullPart(uid, destructible, damageable, xform, IsHullStructure(uid)));
        }

        return known.Parts;
    }

    // Bolting down what already lay aboard leaves as many things there as before.
    private void OnPartAnchored(ref AnchorStateChangedEvent args)
    {
        if (_gridParts.Count > 0 && args.Transform.GridUid is { } grid && _gridParts.TryGetValue(grid, out var known))
            known.Stale = true;
    }

    // A wall broken down to its girder leaves as many things aboard as before.
    private static bool AnyGone(List<HullPart> parts)
    {
        foreach (var part in parts)
        {
            if (part.Destructible.Deleted || part.Damageable.Deleted)
                return true;
        }

        return false;
    }
}

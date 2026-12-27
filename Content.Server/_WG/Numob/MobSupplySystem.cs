using Content.Server.Storage.Components;
using Content.Shared.Cabinet;
using Content.Shared.GameTicking;
using Content.Shared.Lock;
using Content.Shared.Storage;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Knows the supply points of a grid: its lockers, crates, anchored storage and wall cabinets, which mobs take healing
/// items, ammo, weapons and extinguishers from. The list is made per grid when one of its mobs needs something, and
/// again once it is old, so storage placed or built later is found.
/// </summary>
public sealed partial class MobSupplySystem : EntitySystem
{
    private const int GridCap = 32;

    /// <summary>How long a grid's list is used before it is made again.</summary>
    private static readonly TimeSpan ListAge = TimeSpan.FromSeconds(30);

    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, (List<EntityUid> Points, TimeSpan Until)> _grids = new();
    private readonly List<EntityUid> _gone = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _grids.Clear();
    }

    /// <summary>
    /// The storage and wall cabinets on the grid. An entry can be deleted or moved since, so check it with IsPoint.
    /// </summary>
    public List<EntityUid> GetPoints(EntityUid grid)
    {
        var now = _timing.CurTime;
        if (_grids.TryGetValue(grid, out var known) && now < known.Until)
            return known.Points;

        if (_grids.Count >= GridCap)
            Sweep();

        // A new list each time: a caller may still be reading the old one.
        var points = new List<EntityUid>();
        var closets = EntityQueryEnumerator<EntityStorageComponent, TransformComponent>();
        while (closets.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == grid)
                points.Add(uid);
        }

        var shelves = EntityQueryEnumerator<StorageComponent, TransformComponent>();
        while (shelves.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == grid && xform.Anchored)
                points.Add(uid);
        }

        var cabinets = EntityQueryEnumerator<ItemCabinetComponent, TransformComponent>();
        while (cabinets.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.ParentUid == grid && xform.Anchored && !HasComp<StorageComponent>(uid))
                points.Add(uid);
        }

        _grids[grid] = (points, now + ListAge);
        return points;
    }

    /// <summary>Whether the entity is a storage or a wall cabinet standing on a grid.</summary>
    public bool IsPoint(EntityUid uid, TransformComponent? xform = null)
    {
        if (!Resolve(uid, ref xform, false) || !HasComp<MapGridComponent>(xform.ParentUid))
            return false;

        return HasComp<EntityStorageComponent>(uid)
            || xform.Anchored && (HasComp<StorageComponent>(uid) || HasComp<ItemCabinetComponent>(uid));
    }

    /// <summary>
    /// Whether the mob may take from the storage: it is unlocked, or it stands on the mob's home grid.
    /// </summary>
    public bool MayUse(EntityUid mob, EntityUid point)
    {
        return !IsLocked(point)
            || TryComp<MobLeashComponent>(mob, out var leash)
            && leash.HomeGrid != null
            && leash.HomeGrid == Transform(point).GridUid;
    }

    /// <summary>Whether the storage has a lock that is locked.</summary>
    public bool IsLocked(EntityUid point)
    {
        return TryComp<LockComponent>(point, out var locked) && locked.Locked;
    }

    /// <summary>Forgets grids that no longer exist.</summary>
    private void Sweep()
    {
        _gone.Clear();
        foreach (var grid in _grids.Keys)
        {
            if (!Exists(grid))
                _gone.Add(grid);
        }

        foreach (var grid in _gone)
        {
            _grids.Remove(grid);
        }
    }
}

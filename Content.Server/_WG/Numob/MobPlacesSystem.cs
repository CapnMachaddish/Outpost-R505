using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// The places mobs know on a grid, by kind (<see cref="MobPlaceKindPrototype"/>): a mob asks for the nearest free one on
/// its grid, or on the home grid of its leash, and goes there. Each grid's list is looked up once per kind and kept for
/// the kind's refresh time, so asking costs only a walk over that list.
/// </summary>
public sealed partial class MobPlacesSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<(EntityUid Grid, string Kind), PlaceList> _places = new();
    private readonly HashSet<EntityUid> _found = new();

    /// <summary>The places the running list read took from the whitelist lookup.</summary>
    private readonly HashSet<EntityUid> _added = new();
    private readonly List<(EntityUid Grid, string Kind)> _stale = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GridRemovalEvent>(OnGridRemoved);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnGridRemoved(GridRemovalEvent ev)
    {
        _stale.Clear();
        foreach (var key in _places.Keys)
        {
            if (key.Grid == ev.EntityUid)
                _stale.Add(key);
        }

        foreach (var key in _stale)
        {
            _places.Remove(key);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<MobPlaceKindPrototype>())
            _places.Clear();
    }

    /// <summary>
    /// The nearest place of the kind to the mob, on its grid or else its leash's home grid, within
    /// <paramref name="range"/> metres (zero: anywhere on the grid), that no other mob has claimed or rejected.
    /// </summary>
    public bool TryFindPlace(EntityUid mob, ProtoId<MobPlaceKindPrototype> kind, float range, out EntityUid place,
        EntityWhitelist? filter = null)
    {
        place = EntityUid.Invalid;
        if (!_proto.TryIndex(kind, out var prototype))
            return false;

        if (!TryPlaceGrid(mob, out var grid))
            return false;

        var gridUid = grid.Owner;
        var origin = _transform.GetMapCoordinates(mob);
        var best = range > 0f ? range * range : float.MaxValue;
        foreach (var candidate in Places(grid, prototype))
        {
            if (TerminatingOrDeleted(candidate) || Transform(candidate).GridUid != gridUid || !_errands.Free(mob, candidate)
                || filter != null && !_whitelist.IsValid(filter, candidate))
                continue;

            var at = _transform.GetMapCoordinates(candidate);
            if (at.MapId != origin.MapId)
                continue;

            var distance = (at.Position - origin.Position).LengthSquared();
            if (distance >= best)
                continue;

            best = distance;
            place = candidate;
        }

        return place.IsValid();
    }

    /// <summary>Every place of the kind on the mob's grid, or else its leash's home grid, from the cached list.</summary>
    public IReadOnlyList<EntityUid> PlacesFor(EntityUid mob, ProtoId<MobPlaceKindPrototype> kind)
    {
        if (!TryPlaceGrid(mob, out var grid) || !_proto.TryIndex(kind, out var prototype))
            return Array.Empty<EntityUid>();

        return Places(grid, prototype);
    }

    /// <summary>The grid the mob's places are on: the one it stands on, else its leash's home grid.</summary>
    private bool TryPlaceGrid(EntityUid mob, out Entity<MapGridComponent> grid)
    {
        grid = default;
        if ((Transform(mob).GridUid ?? CompOrNull<MobLeashComponent>(mob)?.HomeGrid) is not { } gridUid
            || !TryComp<MapGridComponent>(gridUid, out var gridComp))
            return false;

        grid = (gridUid, gridComp);
        return true;
    }

    /// <summary>Every place of the kind on the grid, from the cached list.</summary>
    public IReadOnlyList<EntityUid> Places(Entity<MapGridComponent> grid, MobPlaceKindPrototype kind)
    {
        var now = _timing.CurTime;
        var key = (grid.Owner, kind.ID);
        if (_places.TryGetValue(key, out var list) && now < list.Until)
            return list.Entities;

        list ??= new PlaceList();
        list.Until = now + kind.Refresh;
        list.Entities.Clear();
        _added.Clear();

        if (kind.Whitelist != null)
        {
            _found.Clear();
            _lookup.GetLocalEntitiesIntersecting(grid.Owner, grid.Comp.LocalAABB, _found,
                kind.Loose ? LookupFlags.Static | LookupFlags.Dynamic : LookupFlags.Static);
            foreach (var uid in _found)
            {
                if (_whitelist.IsValid(kind.Whitelist, uid) && !_whitelist.IsWhitelistPass(kind.Blacklist, uid))
                {
                    list.Entities.Add(uid);
                    _added.Add(uid);
                }
            }
        }

        var marked = EntityQueryEnumerator<MobPlaceComponent, TransformComponent>();
        while (marked.MoveNext(out var uid, out var mark, out var xform))
        {
            if (xform.GridUid == grid.Owner && mark.Kinds.Contains(kind.ID) && !_added.Contains(uid)
                && !_whitelist.IsWhitelistPass(kind.Blacklist, uid))
                list.Entities.Add(uid);
        }

        _places[key] = list;
        return list.Entities;
    }

    private sealed class PlaceList
    {
        public readonly List<EntityUid> Entities = new();
        public TimeSpan Until;
    }
}

using System.Numerics;
using Content.Shared.GameTicking;
using Content.Shared.NPC.Components;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>
/// Knows the home areas of a grid: one box per group of same-faction mobs whose homes lie close together, and one
/// per area marker. The areas of a grid are made once, the first time one of its mobs asks for its area.
/// </summary>
public sealed partial class MobAreaSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly Dictionary<EntityUid, List<MobHomeArea>> _grids = new();
    private readonly List<(EntityUid Uid, MobLeashComponent Leash, string Faction)> _homes = new();
    private readonly List<int> _group = new();
    private readonly Stack<int> _open = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<GridRemovalEvent>(OnGridRemoval);
        SubscribeLocalEvent<MobAreaMarkerComponent, ComponentStartup>(OnMarkerStartup);
        SubscribeLocalEvent<MobAreaMarkerComponent, ComponentShutdown>(OnMarkerShutdown);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _grids.Clear();
    }

    private void OnGridRemoval(GridRemovalEvent args)
    {
        _grids.Remove(args.EntityUid);
    }

    private void OnMarkerStartup(Entity<MobAreaMarkerComponent> ent, ref ComponentStartup args)
    {
        Forget(Transform(ent).ParentUid);
    }

    private void OnMarkerShutdown(Entity<MobAreaMarkerComponent> ent, ref ComponentShutdown args)
    {
        Forget(Transform(ent).ParentUid);
    }

    /// <summary>Drops the areas of a grid whose markers changed, so they are made again on the next ask.</summary>
    private void Forget(EntityUid grid)
    {
        if (!_grids.Remove(grid) || TerminatingOrDeleted(grid))
            return;

        var query = EntityQueryEnumerator<MobAreaComponent>();
        while (query.MoveNext(out var uid, out var area))
        {
            if (area.Grid == grid)
                RemCompDeferred<MobAreaComponent>(uid);
        }
    }

    /// <summary>
    /// The mob's home area, in the local coordinates of its home grid. False for a mob whose leash has no
    /// <see cref="MobLeashComponent.Area"/> or no home on a grid.
    /// </summary>
    public bool TryGetArea(Entity<MobLeashComponent?> ent, out Box2 box, out EntityUid grid)
    {
        box = default;
        grid = default;
        if (!Resolve(ent, ref ent.Comp, false) || !ent.Comp.Area || ent.Comp.HomeGrid is not { } home)
            return false;

        grid = home;
        if (TryComp<MobAreaComponent>(ent, out var own) && own.Grid == home && _grids.ContainsKey(home))
        {
            box = own.Box;
            return true;
        }

        if (!ent.Comp.Home.IsValid(EntityManager) || TerminatingOrDeleted(home))
            return false;

        if (!_grids.TryGetValue(home, out var areas))
        {
            // An area the mob holds from before the grid's areas were dropped is stale.
            if (own != null)
                own.Grid = EntityUid.Invalid;

            _grids[home] = areas = Build(home);
        }

        // Making the grid's areas gives every mob in a group its area, this one included.
        if (!TryComp(ent, out own) || own.Grid != home)
        {
            own = EnsureComp<MobAreaComponent>(ent);
            own.Grid = home;
            own.Box = Join(areas, ent.Comp.Home.Position, Faction(ent), ent.Comp.Margin);
        }

        box = own.Box;
        return true;
    }

    /// <summary>Whether the position lies in the box, which is in the grid's local coordinates.</summary>
    public bool IsInBox(EntityUid grid, Box2 box, MapCoordinates position)
    {
        var xform = Transform(grid);
        return xform.MapID == position.MapId
            && box.Contains(Vector2.Transform(position.Position, _transform.GetInvWorldMatrix(xform)));
    }

    /// <summary>
    /// Makes the areas of a grid: the boxes of its markers first, then one box per group of mobs that have a home
    /// on it and no marker round that home.
    /// </summary>
    private List<MobHomeArea> Build(EntityUid grid)
    {
        var areas = new List<MobHomeArea>();
        var markers = EntityQueryEnumerator<MobAreaMarkerComponent, TransformComponent>();
        while (markers.MoveNext(out _, out var marker, out var xform))
        {
            if (xform.ParentUid == grid)
                areas.Add(new MobHomeArea(null, Box2.CenteredAround(xform.LocalPosition, marker.Size)));
        }

        _homes.Clear();
        _group.Clear();
        var marked = areas.Count;
        var query = EntityQueryEnumerator<MobLeashComponent>();
        while (query.MoveNext(out var uid, out var leash))
        {
            if (!leash.Area || leash.HomeGrid != grid || !leash.Home.IsValid(EntityManager))
                continue;

            var inMarker = false;
            for (var i = 0; i < marked && !inMarker; i++)
            {
                inMarker = areas[i].Box.Contains(leash.Home.Position);
            }

            // A mob in a marker's box gets that box when it asks.
            if (inMarker)
                continue;

            _homes.Add((uid, leash, Faction(uid)));
            _group.Add(-1);
        }

        for (var i = 0; i < _homes.Count; i++)
        {
            if (_group[i] >= 0)
                continue;

            var first = _homes[i];
            var box = new Box2(first.Leash.Home.Position, first.Leash.Home.Position);
            var margin = first.Leash.Margin;
            _group[i] = areas.Count;
            _open.Push(i);
            while (_open.TryPop(out var at))
            {
                var from = _homes[at];
                for (var j = 0; j < _homes.Count; j++)
                {
                    var to = _homes[j];
                    if (_group[j] >= 0
                        || to.Faction != first.Faction
                        || (to.Leash.Home.Position - from.Leash.Home.Position).Length() > MathF.Min(from.Leash.Link, to.Leash.Link))
                        continue;

                    _group[j] = areas.Count;
                    box = box.ExtendToContain(to.Leash.Home.Position);
                    margin = MathF.Max(margin, to.Leash.Margin);
                    _open.Push(j);
                }
            }

            areas.Add(new MobHomeArea(first.Faction, box.Enlarged(margin)));
        }

        for (var i = 0; i < _homes.Count; i++)
        {
            var area = EnsureComp<MobAreaComponent>(_homes[i].Uid);
            area.Grid = grid;
            area.Box = areas[_group[i]].Box;
        }

        _homes.Clear();
        return areas;
    }

    /// <summary>
    /// The box of the marker the home lies in, else of the faction's area it lies in, else of a new area round it.
    /// </summary>
    private static Box2 Join(List<MobHomeArea> areas, Vector2 home, string faction, float margin)
    {
        foreach (var area in areas)
        {
            if ((area.Faction == null || area.Faction == faction) && area.Box.Contains(home))
                return area.Box;
        }

        var created = new MobHomeArea(faction, new Box2(home, home).Enlarged(margin));
        areas.Add(created);
        return created.Box;
    }

    /// <summary>The key mobs of one faction share: the lowest of the mob's faction ids, empty with none.</summary>
    private string Faction(EntityUid uid)
    {
        string? first = null;
        if (!TryComp<NpcFactionMemberComponent>(uid, out var member))
            return string.Empty;

        foreach (var faction in member.Factions)
        {
            if (first == null || string.CompareOrdinal(faction.Id, first) < 0)
                first = faction.Id;
        }

        return first ?? string.Empty;
    }
}

/// <summary>One home area of a grid.</summary>
public sealed class MobHomeArea
{
    /// <summary>
    /// The faction key of the mobs it belongs to. Null for a marker's box, which takes every faction.
    /// </summary>
    public readonly string? Faction;

    /// <summary>The area, in the grid's local coordinates.</summary>
    public readonly Box2 Box;

    public MobHomeArea(string? faction, Box2 box)
    {
        Faction = faction;
        Box = box;
    }
}

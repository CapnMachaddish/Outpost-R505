using System.Numerics;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Xenonids.Fire;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Eye;
using Content.Shared._WG.Xenonids.Weeds;
using Content.Shared.Damage;
using Prometheus;
using Robust.Shared.Map.Components;
using Robust.Shared.Spawners;

namespace Content.Server._WG.Xenonids.Weeds;

/// <summary>
/// Puts away the weeds of nodes on planet ground nobody is near, keeping the node and a list of its tiles, and lays
/// them again before anyone can see them.
/// </summary>
public sealed partial class XenoWeedsSystem
{
    [Dependency] private WGDormancySystem _dormancy = default!;

    /// <summary>Metres to the nearest viewer past which a node's weeds may be put away.</summary>
    public const float PutAwayRange = 96f;

    /// <summary>Metres to the nearest viewer within which they are laid again; well past what a player sees.</summary>
    public const float LayRange = 64f;

    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan PassEvery = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PutAwayBudget = TimeSpan.FromMilliseconds(1);

    private static readonly Gauge WeedsGauge = Metrics.CreateGauge(
        "wg_xeno_weeds",
        "Weeds spread by planted nodes, by whether a hive owns the node and whether they are laid or put away",
        new GaugeConfiguration { LabelNames = ["owner", "state"] });

    private static readonly Gauge NodesGauge = Metrics.CreateGauge(
        "wg_xeno_weed_nodes",
        "Planted weed nodes, by whether a hive owns them",
        new GaugeConfiguration { LabelNames = ["owner"] });

    /// <summary>Nodes with something to do, nearest viewer last; the ones to put away come first, so they wait.</summary>
    private readonly List<(float Distance, EntityUid Node, bool Lay)> _putAwayWork = new();

    private readonly List<(EntityUid Network, Vector2 Position)> _queenEyes = new();
    private readonly HashSet<EntityUid> _touching = new();
    private EntityQuery<WGXenoWeedNodeComponent> _nodeQuery;
    private EntityQuery<AffectableByWeedsComponent> _affectableQuery;
    private TimeSpan _nextSweep;
    private TimeSpan _putAwayAfter;
    private bool _putAwayWild;
    private bool _putAwayHives;

    private void InitializePutAway()
    {
        _nodeQuery = GetEntityQuery<WGXenoWeedNodeComponent>();
        _affectableQuery = GetEntityQuery<AffectableByWeedsComponent>();
        Subs.CVar(_config, WGXenoCVars.WeedsPutAway, value => _putAwayWild = value, true);
        Subs.CVar(_config, WGXenoCVars.WeedsPutAwayHives, value => _putAwayHives = value, true);
        Subs.CVar(_config, WGXenoCVars.WeedsPutAwaySeconds, value => _putAwayAfter = TimeSpan.FromSeconds(value), true);
    }

    private void UpdatePutAway()
    {
        if (_timing.CurTime >= _nextSweep)
        {
            _nextSweep = _timing.CurTime + SweepEvery;
            SweepNodes();
        }

        if (_putAwayWork.Count == 0)
            return;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (_putAwayWork.Count > 0)
        {
            var (_, uid, lay) = _putAwayWork[^1];
            if (!TerminatingOrDeleted(uid) &&
                _nodeQuery.TryComp(uid, out var node) &&
                _xenoWeedsQuery.TryComp(uid, out var weeds))
            {
                var done = lay ? LayWeeds((uid, node, weeds), clock) : PutWeedsAway((uid, node, weeds), clock);
                if (!done)
                    return;
            }

            _putAwayWork.RemoveAt(_putAwayWork.Count - 1);
        }
    }

    /// <summary>Lists the nodes whose weeds are to be laid or put away, from where everyone is.</summary>
    private void SweepNodes()
    {
        _putAwayWork.Clear();
        FindQueenEyes();

        var now = _timing.CurTime;
        int wildNodes = 0, wildLaid = 0, wildAway = 0, hiveNodes = 0, hiveLaid = 0, hiveAway = 0;

        // A site's own stash pauses what stands in it, nodes included.
        var query = AllEntityQuery<WGXenoWeedNodeComponent, XenoWeedsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var node, out var weeds, out var xform))
        {
            var hive = _hive.HasHive(uid);
            if (hive)
            {
                hiveNodes++;
                hiveLaid += weeds.Spread.Count;
                hiveAway += node.Tiles.Count;
            }
            else
            {
                wildNodes++;
                wildLaid += weeds.Spread.Count;
                wildAway += node.Tiles.Count;
            }

            var distance = (hive ? _putAwayHives : _putAwayWild) ? NearestViewer(xform) : 0f;
            if (distance <= PutAwayRange)
            {
                node.IdleSince = null;
                if (distance <= LayRange && node.Tiles.Count > 0)
                    _putAwayWork.Add((distance, uid, true));

                continue;
            }

            node.IdleSince ??= now;
            if (weeds.Spread.Count > 0 && now - node.IdleSince >= _putAwayAfter && now >= node.NextPass)
                _putAwayWork.Add((float.MaxValue, uid, false));
        }

        _putAwayWork.Sort(static (a, b) => b.Distance.CompareTo(a.Distance));

        NodesGauge.WithLabels("wild").Set(wildNodes);
        NodesGauge.WithLabels("hive").Set(hiveNodes);
        WeedsGauge.WithLabels("wild", "laid").Set(wildLaid);
        WeedsGauge.WithLabels("wild", "away").Set(wildAway);
        WeedsGauge.WithLabels("hive", "laid").Set(hiveLaid);
        WeedsGauge.WithLabels("hive", "away").Set(hiveAway);
    }

    /// <summary>A queen looks through her eye without being where it is, and dormancy counts only her body.</summary>
    private void FindQueenEyes()
    {
        _queenEyes.Clear();
        var eyes = EntityQueryEnumerator<QueenEyeComponent, TransformComponent>();
        while (eyes.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid is { } map && _dormancy.PlanetOf(map) is { } network)
                _queenEyes.Add((network, _transform.GetWorldPosition(xform)));
        }
    }

    /// <summary>Metres from a node to the nearest viewer on its planet; 0 anywhere but on a planet's own ground.</summary>
    private float NearestViewer(TransformComponent xform)
    {
        if (xform.MapUid is not { } map || xform.GridUid != map || _dormancy.PlanetOf(map) is not { } network)
            return 0f;

        var position = _transform.GetWorldPosition(xform);
        var nearest = float.MaxValue;
        foreach (var viewer in _dormancy.Viewers(network))
        {
            nearest = MathF.Min(nearest, Vector2.Distance(position, viewer));
        }

        foreach (var (eyeNetwork, eye) in _queenEyes)
        {
            if (eyeNetwork == network)
                nearest = MathF.Min(nearest, Vector2.Distance(position, eye));
        }

        return nearest;
    }

    /// <summary>Puts away the weeds of a node that nothing depends on; false when the tick's budget ran out first.</summary>
    private bool PutWeedsAway(Entity<WGXenoWeedNodeComponent, XenoWeedsComponent> ent, System.Diagnostics.Stopwatch clock)
    {
        var spread = ent.Comp2.Spread;
        if (Transform(ent).GridUid is { } gridUid && _mapGridQuery.TryComp(gridUid, out var grid))
        {
            for (var i = spread.Count - 1; i >= 0; i--)
            {
                if (clock.Elapsed > PutAwayBudget)
                    return false;

                var uid = spread[i];
                if (!CanPutAway(uid, ent, (gridUid, grid), out var tile))
                    continue;

                // The dying weeds take themselves off the list.
                ent.Comp1.Tiles.Add(tile);
                Del(uid);
            }
        }

        ent.Comp1.NextPass = _timing.CurTime + PassEvery;
        return true;
    }

    /// <summary>
    /// Whether weeds can come and go unnoticed: whole, done spreading, alone on their tile and with nobody on them. A
    /// plant or a wall sharing the tile keeps them, as the biome lays nothing on a tile that has something on it.
    /// </summary>
    private bool CanPutAway(EntityUid uid, Entity<WGXenoWeedNodeComponent, XenoWeedsComponent> node, Entity<MapGridComponent> grid, out Vector2i tile)
    {
        tile = default;
        if (TerminatingOrDeleted(uid) ||
            !_xenoWeedsQuery.TryComp(uid, out var weeds) ||
            weeds.Source != node.Owner ||
            weeds.LocalWeeded.Count > 0 ||
            weeds.WeedboundStructures.Count > 0 ||
            MetaData(uid).EntityPrototype?.ID != node.Comp2.Spawns.Id ||
            HasComp<XenoWeedsSpreadingComponent>(uid) ||
            HasComp<XenoWeedsBurningComponent>(uid) ||
            HasComp<TimedDespawnComponent>(uid) ||
            TryComp(uid, out DamageableComponent? damageable) && damageable.TotalDamage > 0)
        {
            return false;
        }

        var xform = Transform(uid);
        if (!xform.Anchored || xform.GridUid != grid.Owner)
            return false;

        tile = _map.CoordinatesToTile(grid, grid.Comp, xform.Coordinates);
        _anchored.Clear();
        _map.GetAnchoredEntities(grid, tile, _anchored);
        if (_anchored.Count != 1)
            return false;

        _touching.Clear();
        _physics.GetContactingEntities(uid, _touching);
        foreach (var other in _touching)
        {
            if (_affectableQuery.HasComp(other))
                return false;
        }

        return true;
    }

    /// <summary>Lays a node's weeds again; false when the tick's budget ran out first.</summary>
    private bool LayWeeds(Entity<WGXenoWeedNodeComponent, XenoWeedsComponent> ent, System.Diagnostics.Stopwatch clock)
    {
        var tiles = ent.Comp1.Tiles;
        if (Transform(ent).GridUid is not { } gridUid || !_mapGridQuery.TryComp(gridUid, out var gridComp))
            return true;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        for (var i = tiles.Count - 1; i >= 0; i--)
        {
            if (clock.Elapsed > PutAwayBudget)
                return false;

            // Ground that isn't loaded yet gets its weeds once it is.
            var tile = tiles[i];
            if (!_map.TryGetTileRef(gridUid, gridComp, tile, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            tiles.RemoveAt(i);
            if (!CanSpreadWeedsPopup(grid, tile, null, null, ent.Comp2.SpreadsOnSemiWeedable) || !ClearForWeeds(grid, tile, ent.Comp2.Level))
                continue;

            var weeds = SpawnAttachedTo(ent.Comp2.Spawns, _map.GridTileToLocal(gridUid, gridComp, tile));
            RemComp<XenoWeedsSpreadingComponent>(weeds);
            AssignSource(weeds, (ent.Owner, ent.Comp2));
            _hive.SetSameHive(ent.Owner, weeds);
        }

        return true;
    }

    /// <summary>Whether weeds of a level can go on a tile, as when they spread; removes weaker weeds in their place.</summary>
    private bool ClearForWeeds(Entity<MapGridComponent> grid, Vector2i tile, int level)
    {
        EntityUid? weaker = null;
        _anchored.Clear();
        _map.GetAnchoredEntities(grid, tile, _anchored);
        foreach (var uid in _anchored)
        {
            if (_airtightQuery.TryComp(uid, out var airtight) &&
                airtight.AirBlocked &&
                !_tag.HasTag(uid, IgnoredTag) &&
                !_allowWeedSpreadQuery.HasComp(uid))
            {
                return false;
            }

            if (!_xenoWeedsQuery.TryComp(uid, out var weeds))
                continue;

            if (weeds.Level >= level)
                return false;

            weaker = uid;
        }

        if (weaker != null)
            Del(weaker.Value);

        return true;
    }
}

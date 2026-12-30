using System.Linq;
using System.Numerics;
using Content.Server._WG.Caverns;
using Content.Server._WG.PlanetMap;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Planets;
using Content.Server.Parallax;
using Content.Shared._WG.PlanetMap;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Xenonids.Wild;

/// <summary>
/// Grows wild hives in a cavern (<see cref="WGWildHiveRangeComponent"/>), each a short walk from one of its mouths, with
/// a marker pylon on the surface lip above and a site signal over it on the planet map, and grows another a while after
/// one is destroyed.
/// </summary>
public sealed partial class WGWildHiveDirectorSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private WGWildHiveSystem _wild = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private WGCavernStairsSystem _stairs = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(10);

    /// <summary>How long a slot waits after a placement found no room.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromSeconds(60);

    /// <summary>The biome's chunk size, which <see cref="SharedBiomeSystem"/> keeps to itself.</summary>
    private const int BiomeChunk = 8;

    private static readonly Vector2i[] Steps = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private static readonly LocId SiteName = "wg-wild-hive-site-name";

    private TimeSpan _nextTick;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextTick)
            return;

        _nextTick = now + Tick;
        var query = EntityQueryEnumerator<WGCavernGroundComponent>();
        while (query.MoveNext(out var ground, out var link))
        {
            if (TryComp<WGWildHiveRangeComponent>(link.Cavern, out var range))
                Tend((ground, link), (link.Cavern, range), now);
        }
    }

    private void Tend(Entity<WGCavernGroundComponent> ground, Entity<WGWildHiveRangeComponent> range, TimeSpan now)
    {
        var comp = range.Comp;
        if (!comp.Started)
        {
            comp.Started = true;
            for (var i = 0; i < comp.MaxHives; i++)
            {
                comp.Pending.Add(now);
            }
        }

        // A destroyed hive's slot opens again after a while.
        for (var i = comp.Hives.Count - 1; i >= 0; i--)
        {
            if (!TerminatingOrDeleted(comp.Hives[i]))
            {
                if (TryComp<WGWildHiveComponent>(comp.Hives[i], out var hive) && hive.Marker == null &&
                    _wild.Remaining <= TimeSpan.Zero &&
                    ground.Comp.Mouths.FirstOrDefault(m => m.Origin == hive.Mouth) is { } mouth)
                    Reveal(ground, comp, hive, mouth);

                continue;
            }

            comp.Hives.RemoveAt(i);
            comp.Pending.Add(now + comp.RegrowMin + (comp.RegrowMax - comp.RegrowMin) * _random.NextDouble());
        }

        if (comp.Pending.Count == 0)
            return;

        var due = comp.Pending.IndexOf(comp.Pending.Min());
        if (comp.Pending[due] > now)
            return;

        if (TryGrowHive(ground, range) != null)
            comp.Pending.RemoveAt(due);
        else
            comp.Pending[due] = now + Retry;
    }

    /// <summary>Grows a hive by a mouth no other hive holds; the core, or null if none had room.</summary>
    public EntityUid? TryGrowHive(Entity<WGCavernGroundComponent> ground, Entity<WGWildHiveRangeComponent> range)
    {
        var cavern = range.Owner;
        if (!TryComp<MapGridComponent>(cavern, out var grid) || !TryComp<BiomeComponent>(cavern, out var biome))
            return null;

        var taken = range.Comp.Hives
            .Select(h => CompOrNull<WGWildHiveComponent>(h)?.Mouth)
            .OfType<Vector2i>()
            .ToHashSet();
        // The gate is where everyone comes down; hives keep to the other mouths.
        var mouths = ground.Comp.Mouths.Where(m => m.Kind != WGCavernMouthKind.Gate && !taken.Contains(m.Origin)).ToList();
        _random.Shuffle(mouths);

        foreach (var mouth in mouths.Take(3))
        {
            if (PlaceCore((cavern, biome, grid), range.Comp, mouth.Origin) is not { } core)
                continue;

            var hive = EnsureComp<WGWildHiveComponent>(core);
            hive.Mouth = mouth.Origin;
            if (_wild.Remaining <= TimeSpan.Zero)
                Reveal(ground, range.Comp, hive, mouth);

            range.Comp.Hives.Add(core);
            Log.Info($"Grew a wild hive {ToPrettyString(core)} by the cavern mouth at {mouth.Origin} under {ToPrettyString(ground)}.");
            return core;
        }

        return null;
    }

    /// <summary>Spawns a core in open cavern floor a short walk from a mouth's landing.</summary>
    private EntityUid? PlaceCore(Entity<BiomeComponent, MapGridComponent> cavern, WGWildHiveRangeComponent range, Vector2i landing)
    {
        var reach = range.MaxWalk + 4;
        var area = new Box2i(landing - new Vector2i(reach, reach), landing + new Vector2i(reach, reach));
        var held = Hold(cavern, area);
        try
        {
            if (OpenTileNear((cavern.Owner, cavern.Comp2), landing, area, range.MinWalk, range.MaxWalk) is not { } tile)
                return null;

            return SpawnAttachedTo(range.Core, _map.GridTileToLocal(cavern.Owner, cavern.Comp2, tile));
        }
        finally
        {
            _biome.WgReleaseChunks(cavern.Owner, held);
        }
    }

    /// <summary>Retry a blocked lip on the next director tick without moving the inhabited core.</summary>
    private void Reveal(Entity<WGCavernGroundComponent> ground, WGWildHiveRangeComponent range,
        WGWildHiveComponent hive, WGCavernMouth mouth)
    {
        if (PlaceMarker(ground, range, mouth) is not { } marker)
            return;

        hive.Marker = marker;
        hive.Signal = SpawnSignal(ground, marker);
    }

    /// <summary>Puts the marker pylon on a clear tile of a mouth's lip, if one is.</summary>
    private EntityUid? PlaceMarker(Entity<WGCavernGroundComponent> ground, WGWildHiveRangeComponent range, WGCavernMouth mouth)
    {
        if (!TryComp<MapGridComponent>(ground, out var grid))
            return null;

        var held = TryComp<BiomeComponent>(ground, out var biome)
            ? Hold((ground, biome, grid), new Box2i(mouth.Min - new Vector2i(2, 2), mouth.Max + new Vector2i(3, 3)))
            : new List<Vector2i>();
        try
        {
            var ring = mouth.Ring.Where(t => t != mouth.ClimbTile).ToList();
            _random.Shuffle(ring);
            foreach (var tile in ring)
            {
                if (!_map.TryGetTileRef(ground, grid, tile, out var tileRef) || _turf.IsSpace(tileRef)
                    || _turf.IsTileBlocked(ground, tile, CollisionGroup.Impassable, grid))
                    continue;

                return SpawnAttachedTo(range.Marker, _map.GridTileToLocal(ground, grid, tile));
            }

            return null;
        }
        finally
        {
            _biome.WgReleaseChunks(ground, held);
        }
    }

    /// <summary>Puts a site signal on the world's orbit layer over a marker, unidentified until someone reaches it.</summary>
    private EntityUid? SpawnSignal(EntityUid ground, EntityUid marker)
    {
        var orbit = EntityUid.Invalid;
        var networks = EntityQueryEnumerator<WGPlanetNetworkComponent>();
        while (networks.MoveNext(out var network))
        {
            if (network.GroundMap == ground)
                orbit = network.OrbitMap;
        }

        if (TerminatingOrDeleted(orbit) || !TryComp<MapGridComponent>(ground, out var grid))
            return null;

        var tile = _map.TileIndicesFor(ground, grid, Transform(marker).Coordinates);
        var signal = SpawnAttachedTo(WGPlanetPoiSystem.SignalProto, new EntityCoordinates(orbit, new Vector2(tile.X + 0.5f, tile.Y + 0.5f)));
        _meta.SetEntityName(signal, Loc.GetString("wg-poi-unknown-signal"));

        var comp = EnsureComp<WGPoiSignalComponent>(signal);
        comp.Ground = ground;
        comp.Origin = tile;
        comp.Name = SiteName;
        EnsureComp<WGPlanetMapMarkerComponent>(signal).Kind = WGPlanetMapSiteKind.Hive;
        return signal;
    }

    /// <summary>Loads and holds an area's chunks; returns those it held that nothing else did, for releasing after.</summary>
    private List<Vector2i> Hold(Entity<BiomeComponent, MapGridComponent> layer, Box2i area)
    {
        var low = SharedMapSystem.GetChunkIndices(area.BottomLeft, BiomeChunk);
        var high = SharedMapSystem.GetChunkIndices(area.TopRight - Vector2i.One, BiomeChunk);
        var already = new HashSet<Vector2i>();
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
        {
            var origin = new Vector2i(x, y) * BiomeChunk;
            if (_biome.WgIsHeld(layer.Owner, origin))
                already.Add(origin);
        }

        return _biome.WgHoldArea(layer, area).Where(chunk => !already.Contains(chunk)).ToList();
    }

    /// <summary>A random open tile a walk away from a landing, preferring one in the open with all eight neighbours clear.</summary>
    private Vector2i? OpenTileNear(Entity<MapGridComponent> grid, Vector2i landing, Box2i area, int minWalk, int maxWalk)
    {
        var steps = new Dictionary<Vector2i, int> { [landing] = 0 };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(landing);
        var candidates = new List<Vector2i>();
        while (queue.TryDequeue(out var at))
        {
            var walked = steps[at];
            if (walked >= minWalk && !_stairs.IsNearOpening(grid.Owner, at))
                candidates.Add(at);
            if (walked >= maxWalk)
                continue;

            foreach (var step in Steps)
            {
                var next = at + step;
                if (!area.Contains(next) || steps.ContainsKey(next) || !Open(grid, next))
                    continue;

                steps[next] = walked + 1;
                queue.Enqueue(next);
            }
        }

        var roomy = candidates.Where(c => Neighbours(c).All(n => steps.ContainsKey(n) || Open(grid, n))).ToList();
        if (roomy.Count > 0)
            return _random.Pick(roomy);

        return candidates.Count == 0 ? null : _random.Pick(candidates);
    }

    private bool Open(Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _map.TryGetTileRef(grid, grid.Comp, tile, out var tileRef) && !_turf.IsSpace(tileRef)
               && !_turf.IsTileBlocked(grid, tile, CollisionGroup.Impassable, grid.Comp);
    }

    private static IEnumerable<Vector2i> Neighbours(Vector2i tile)
    {
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            if (x != 0 || y != 0)
                yield return tile + new Vector2i(x, y);
        }
    }
}

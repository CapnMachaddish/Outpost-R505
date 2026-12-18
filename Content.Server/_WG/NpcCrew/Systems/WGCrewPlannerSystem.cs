using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Shared.Doors.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared._Mono.FireControl;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>One planned post: where a crewman of a role stands, and what the planner saw there.</summary>
public readonly record struct WGCrewPost(
    EntityCoordinates Coordinates,
    ProtoId<WGCrewRolePrototype> Role,
    WGCrewPostKind Kind);

public enum WGCrewPostKind : byte
{
    Marker,
    Helm,
    Radio,
    Dock,
    Deck,
    Gunnery,
}

/// <summary>
/// Decides where crew go on a grid. Spawn markers win when the map has any; otherwise a pilot beside the shuttle console, a
/// radio officer beside that, a deckhand inside each airlock and the rest on the most open deck tiles, spread out.
/// Posts keep to breathable deck; a console with none beside it, or a hull with none at all, is manned from open
/// deck, and whoever is posted there is spawned in a void kit.
/// </summary>
public sealed partial class WGCrewPlannerSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private MobEvaSystem _eva = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";

    private static readonly TimeSpan DeckPostCacheTime = TimeSpan.FromMinutes(5);
    private readonly Dictionary<EntityUid, (TimeSpan Until, List<WGCrewPost> Posts)> _deckPosts = new();
    private TimeSpan _nextPrune;

    /// <summary>Minimum Chebyshev distance in tiles between deck posts and anything else.</summary>
    private const int DeckSpacing = 3;

    private static readonly Vector2i[] Neighbours =
    {
        new(0, -1), new(1, 0), new(0, 1), new(-1, 0),
    };

    /// <summary>How far in tiles from a gunnery console its gunner may be posted when the tiles beside it are taken.</summary>
    private const int StandRadius = 3;

    private static readonly HashSet<Vector2i> NoTiles = new();

    /// <summary>Patrol posts on deck for a grid, replanned at most every five minutes since the tile scan is costly.</summary>
    public IReadOnlyList<WGCrewPost> DeckPosts(EntityUid grid)
    {
        var now = _timing.CurTime;
        if (_deckPosts.TryGetValue(grid, out var cached) && now < cached.Until && !TerminatingOrDeleted(grid))
            return cached.Posts;
        // A map's own grid is a world's open ground, not a deck: planning it walks every tile of the world.
        if (HasComp<MapComponent>(grid))
            return Array.Empty<WGCrewPost>();
        var posts = Plan(grid, 4).Where(post => post.Kind == WGCrewPostKind.Deck).ToList();
        _deckPosts[grid] = (now + DeckPostCacheTime, posts);
        return posts;
    }

    private static readonly TimeSpan ReachCacheTime = TimeSpan.FromMinutes(1);
    private readonly Dictionary<EntityUid, (TimeSpan Until, HashSet<Vector2i> Tiles)> _reach = new();

    private static readonly Vector2i[] Diagonals =
    {
        new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
    };

    /// <summary>
    /// Whether a crewman can walk to the place or a tile beside it, diagonals counted: deck joined to a shuttle console on foot,
    /// through doors. True on a grid with no shuttle console or no such deck, where nothing is known.
    /// </summary>
    public bool Reachable(EntityUid grid, EntityCoordinates at)
    {
        return Reachable(grid, at, true);
    }

    /// <summary>Whether a tile straight beside the place, not on a diagonal, is deck a crewman can walk to.</summary>
    public bool ReachableSide(EntityUid grid, EntityCoordinates at)
    {
        return Reachable(grid, at, false);
    }

    private bool Reachable(EntityUid grid, EntityCoordinates at, bool diagonals)
    {
        if (!TryComp(grid, out MapGridComponent? gridComp) || HasComp<MapComponent>(grid) || TooBigToScan(gridComp))
            return true;

        var now = _timing.CurTime;
        if (!_reach.TryGetValue(grid, out var cached) || now >= cached.Until)
        {
            var helmTiles = new List<Vector2i>();
            var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid == grid && xform.Anchored)
                    helmTiles.Add(_map.TileIndicesFor(grid, gridComp, xform.Coordinates));
            }

            var tiles = Joined(FreeTiles(grid, gridComp), DoorTiles(grid, gridComp), helmTiles);
            cached = (now + ReachCacheTime, tiles);
            _reach[grid] = cached;
        }

        if (cached.Tiles.Count == 0)
            return true;

        var tile = _map.TileIndicesFor(grid, gridComp, at);
        if (cached.Tiles.Contains(tile))
            return true;
        foreach (var offset in Neighbours)
        {
            if (cached.Tiles.Contains(tile + offset))
                return true;
        }

        if (!diagonals)
            return false;

        foreach (var offset in Diagonals)
        {
            if (cached.Tiles.Contains(tile + offset))
                return true;
        }

        return false;
    }

    private readonly Dictionary<EntityUid, (TimeSpan Until, Dictionary<Vector2i, int> Depths)> _depths = new();

    /// <summary>The largest grid area, in tiles, scanned whole for reach and depth: a station is left unscanned.</summary>
    private const float MaxScanArea = 200 * 200;

    private static bool TooBigToScan(MapGridComponent gridComp)
    {
        return gridComp.LocalAABB.Width * gridComp.LocalAABB.Height > MaxScanArea;
    }

    /// <summary>
    /// How many tiles in from space the place lies: 0 on the hull's outer edge, more further in. Repairs go outside
    /// in by it. 0 off a grid or where nothing is known.
    /// </summary>
    public int SpaceDepth(EntityUid grid, EntityCoordinates at)
    {
        if (!TryComp(grid, out MapGridComponent? gridComp) || HasComp<MapComponent>(grid) || TooBigToScan(gridComp))
            return 0;

        var now = _timing.CurTime;
        if (!_depths.TryGetValue(grid, out var cached) || now >= cached.Until)
        {
            var depths = new Dictionary<Vector2i, int>();
            var queue = new Queue<Vector2i>();
            var tiles = new HashSet<Vector2i>();
            var all = _map.GetAllTilesEnumerator(grid, gridComp);
            while (all.MoveNext(out var tileRef))
                tiles.Add(tileRef.Value.GridIndices);

            foreach (var tile in tiles)
            {
                foreach (var offset in Neighbours)
                {
                    if (tiles.Contains(tile + offset))
                        continue;
                    depths[tile] = 0;
                    queue.Enqueue(tile);
                    break;
                }
            }

            while (queue.TryDequeue(out var tile))
            {
                var next = depths[tile] + 1;
                foreach (var offset in Neighbours)
                {
                    var neighbour = tile + offset;
                    if (!tiles.Contains(neighbour) || depths.ContainsKey(neighbour))
                        continue;
                    depths[neighbour] = next;
                    queue.Enqueue(neighbour);
                }
            }

            cached = (now + ReachCacheTime, depths);
            _depths[grid] = cached;
        }

        return cached.Depths.GetValueOrDefault(_map.TileIndicesFor(grid, gridComp, at));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_deckPosts.Count == 0 && _reach.Count == 0 && _depths.Count == 0 || _timing.CurTime < _nextPrune)
            return;
        _nextPrune = _timing.CurTime + TimeSpan.FromSeconds(30);
        foreach (var (grid, entry) in _reach.ToArray())
        {
            if (TerminatingOrDeleted(grid) || _timing.CurTime >= entry.Until)
                _reach.Remove(grid);
        }
        foreach (var (grid, entry) in _depths.ToArray())
        {
            if (TerminatingOrDeleted(grid) || _timing.CurTime >= entry.Until)
                _depths.Remove(grid);
        }
        foreach (var (grid, entry) in _deckPosts.ToArray())
        {
            if (TerminatingOrDeleted(grid) || _timing.CurTime >= entry.Until)
                _deckPosts.Remove(grid);
        }
    }

    public List<WGCrewPost> Plan(EntityUid grid, int deckhands = 2)
    {
        var posts = new List<WGCrewPost>();
        if (!TryComp(grid, out MapGridComponent? found))
            return posts;

        // A non-nullable copy for the local function below, which can't see the null check.
        MapGridComponent gridComp = found;

        // Mapper intent wins.
        var hasMarkers = false;
        var markers = EntityQueryEnumerator<WGCrewSpawnPointComponent, TransformComponent>();
        while (markers.MoveNext(out _, out var marker, out var xform))
        {
            if (xform.GridUid != grid)
                continue;
            hasMarkers = true;
            if (IsStandable(grid, _map.TileIndicesFor(grid, gridComp, xform.Coordinates), gridComp))
                posts.Add(new WGCrewPost(xform.Coordinates, marker.Role, WGCrewPostKind.Marker));
        }

        if (hasMarkers)
            return posts;

        var open = FreeTiles(grid, gridComp);
        var helms = new List<(EntityUid Uid, TransformComponent Xform)>();
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var console, out _, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                helms.Add((console, xform));
        }

        // Only deck joined to a shuttle console on foot, doors counted as deck: a crewman posted in a compartment sealed off from
        // the rest of the ship could never walk out of it.
        var doors = DoorTiles(grid, gridComp);
        var helmTiles = helms.Select(entry => _map.TileIndicesFor(grid, gridComp, entry.Xform.Coordinates)).ToList();
        var joined = Joined(open, doors, helmTiles);
        if (joined.Count > 0)
            open.IntersectWith(joined);

        var free = open.Where(tile => HasSafeAir(grid, tile)).ToHashSet();
        // Air joined to the shuttle console through air, so no post is reached only across vacuum.
        var aired = Joined(free, doors, helmTiles);
        if (aired.Count > 0)
            free.IntersectWith(aired);
        // A hull with no air anywhere is crewed on its open deck.
        if (free.Count == 0)
            free = open;
        var taken = new HashSet<Vector2i>();

        // The shuttle console, and a radio post beside it. Consoles square to the hull come first, as the pilot picks one of them
        // over a turned console however near, so it is posted where it will fly from.
        foreach (var (_, xform) in helms.OrderByDescending(entry => WGPilotDutySystem.IsSquareHelm(entry.Xform.LocalRotation))
                     .ThenBy(entry => entry.Uid.Id))
        {
            var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            // An open cockpit is flown from the vacuum beside it.
            var deck = free;
            if (!TryNeighbour(tile, deck, taken, out var helm))
            {
                deck = open;
                if (!TryNeighbour(tile, deck, taken, out helm))
                    continue;
            }

            Add(helm, WGCrewRoles.Pilot, WGCrewPostKind.Helm);
            if (TryNeighbour(tile, deck, taken, out var radio))
                Add(radio, WGCrewRoles.RadioOperator, WGCrewPostKind.Radio);
            break;
        }

        var gunnery = EntityQueryEnumerator<FireControlConsoleComponent, TransformComponent>();
        while (gunnery.MoveNext(out _, out _, out var gunneryTransform))
        {
            if (gunneryTransform.GridUid != grid || !gunneryTransform.Anchored)
                continue;
            var tile = _map.TileIndicesFor(grid, gridComp, gunneryTransform.Coordinates);
            // The gunner walks to its console from wherever it is posted, so a ship never goes without one: a console
            // boxed in by the shuttle console's tile takes the nearest free tile, and failing that shares the shuttle console's.
            // A console with no air beside it is not worked from the next room over.
            if (TryNeighbour(tile, free, taken, out var post) || TryNeighbour(tile, open, taken, out post)
                || TryNear(tile, free, taken, out post) || TryNear(tile, free, NoTiles, out post))
                Add(post, WGCrewRoles.Gunner, WGCrewPostKind.Gunnery);
        }

        // The first free tile inside each airlock.
        var docks = EntityQueryEnumerator<DockingComponent, TransformComponent>();
        while (docks.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid != grid || !xform.Anchored)
                continue;

            var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
            // A dock mates along its local -Y, so inward is the other way.
            var outward = xform.LocalRotation.RotateVec(new Vector2(0f, -1f));
            var inward = new Vector2i((int) MathF.Round(-outward.X), (int) MathF.Round(-outward.Y));
            for (var i = 1; i <= 3; i++)
            {
                var candidate = new Vector2i(tile.X + inward.X * i, tile.Y + inward.Y * i);
                if (!free.Contains(candidate) || taken.Contains(candidate))
                    continue;

                Add(candidate, WGCrewRoles.Deckhand, WGCrewPostKind.Dock);
                break;
            }
        }

        // Open deck: the most open tiles, kept apart.
        foreach (var tile in free.OrderByDescending(t => Openness(t, free)).ThenBy(t => t.X).ThenBy(t => t.Y))
        {
            if (deckhands <= 0)
                break;

            if (taken.Any(t => Chebyshev(t, tile) < DeckSpacing))
                continue;

            Add(tile, WGCrewRoles.Deckhand, WGCrewPostKind.Deck);
            deckhands--;
        }

        return posts;

        void Add(Vector2i tile, ProtoId<WGCrewRolePrototype> role, WGCrewPostKind kind)
        {
            taken.Add(tile);
            posts.Add(new WGCrewPost(_map.GridTileToLocal(grid, gridComp, tile), role, kind));
        }
    }

    /// <summary>
    /// A cluster of free tiles in the most open part of the deck, which on a hauler is its hold. Used to put cargo
    /// aboard a hull that has no markers for it.
    /// </summary>
    public List<EntityCoordinates> HoldTiles(EntityUid grid, int count)
    {
        var tiles = new List<EntityCoordinates>();
        if (count <= 0 || !TryComp<MapGridComponent>(grid, out var gridComp))
            return tiles;

        var open = FreeTiles(grid, gridComp);
        var free = open.Where(tile => HasSafeAir(grid, tile)).ToHashSet();
        // A hull with no air anywhere, such as an automated one, stows its cargo on its open deck.
        if (free.Count == 0)
            free = open;
        if (free.Count == 0)
            return tiles;

        var centre = free.OrderByDescending(tile => Openness(tile, free)).ThenBy(tile => tile.X).ThenBy(tile => tile.Y).First();
        foreach (var tile in free.OrderBy(tile => Chebyshev(tile, centre)).ThenBy(tile => tile.X).ThenBy(tile => tile.Y).Take(count))
        {
            tiles.Add(_map.GridTileToLocal(grid, gridComp, tile));
        }

        return tiles;
    }

    /// <summary>
    /// Tiles in the hold for crates, picked so none walls off a route: open deck all round first, else a tile that
    /// leaves the deck around it joined up and blocks no door or machine. Fewer than asked when the deck is too tight.
    /// </summary>
    public List<EntityCoordinates> CargoTiles(EntityUid grid, int count)
    {
        var tiles = new List<EntityCoordinates>();
        if (count <= 0 || !TryComp<MapGridComponent>(grid, out var gridComp))
            return tiles;

        var free = FreeTiles(grid, gridComp);
        var hold = free.Where(tile => HasSafeAir(grid, tile)).ToHashSet();
        // A hull with no air anywhere, such as an automated one, stows its cargo on its open deck.
        if (hold.Count == 0)
            hold = new HashSet<Vector2i>(free);
        if (hold.Count == 0)
            return tiles;

        // Doors count as deck: a crate must not cut the way to one.
        var walkable = new HashSet<Vector2i>(free);
        var doors = new HashSet<Vector2i>();
        var query = EntityQueryEnumerator<DoorComponent, TransformComponent>();
        while (query.MoveNext(out _, out var door, out var xform))
        {
            // A door nobody can bump, click or pry open, such as a shut blast door, is no way through.
            if (xform.GridUid == grid && xform.Anchored && (door.BumpOpen || door.ClickOpen || door.CanPry
                    || door.State == DoorState.Open))
                doors.Add(_map.TileIndicesFor(grid, gridComp, xform.Coordinates));
        }

        walkable.UnionWith(doors);
        var centre = hold.OrderByDescending(tile => Openness(tile, hold)).ThenBy(tile => tile.X).ThenBy(tile => tile.Y).First();
        var order = hold.OrderBy(tile => Chebyshev(tile, centre)).ThenBy(tile => tile.X).ThenBy(tile => tile.Y).ToList();
        foreach (var open in new[] { true, false })
        {
            foreach (var tile in order)
            {
                if (tiles.Count >= count)
                    return tiles;

                if (!walkable.Contains(tile) || NearDoor(tile, doors)
                    || !(open ? ClearAround(tile, walkable) : Harmless(grid, gridComp, tile, walkable)))
                    continue;

                walkable.Remove(tile);
                tiles.Add(_map.GridTileToLocal(grid, gridComp, tile));
            }
        }

        return tiles;
    }

    /// <summary>The anchored doors' tiles on the grid.</summary>
    private HashSet<Vector2i> DoorTiles(EntityUid grid, MapGridComponent gridComp)
    {
        var doors = new HashSet<Vector2i>();
        var query = EntityQueryEnumerator<DoorComponent, TransformComponent>();
        while (query.MoveNext(out _, out var door, out var xform))
        {
            // A door nobody can bump, click or pry open, such as a shut blast door, is no way through.
            if (xform.GridUid == grid && xform.Anchored && (door.BumpOpen || door.ClickOpen || door.CanPry
                    || door.State == DoorState.Open))
                doors.Add(_map.TileIndicesFor(grid, gridComp, xform.Coordinates));
        }

        return doors;
    }

    /// <summary>
    /// The deck tiles a walker reaches from beside any of the start tiles, stepping between deck tiles and through
    /// doors. Doors themselves are left out of the result.
    /// </summary>
    private static HashSet<Vector2i> Joined(HashSet<Vector2i> deck, HashSet<Vector2i> doors, List<Vector2i> starts)
    {
        var seen = new HashSet<Vector2i>();
        var queue = new Queue<Vector2i>();
        foreach (var start in starts)
        {
            foreach (var offset in Neighbours)
            {
                var next = start + offset;
                if ((deck.Contains(next) || doors.Contains(next)) && seen.Add(next))
                    queue.Enqueue(next);
            }
        }

        while (queue.TryDequeue(out var tile))
        {
            foreach (var offset in Neighbours)
            {
                var next = tile + offset;
                if ((deck.Contains(next) || doors.Contains(next)) && seen.Add(next))
                    queue.Enqueue(next);
            }
        }

        seen.ExceptWith(doors);
        return seen;
    }

    /// <summary>Whether a tile is a door or one of the eight round it.</summary>
    private static bool NearDoor(Vector2i tile, HashSet<Vector2i> doors)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if (doors.Contains(new Vector2i(tile.X + x, tile.Y + y)))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether all eight tiles round a tile are deck: a crate there can be walked round on every side.</summary>
    private static bool ClearAround(Vector2i tile, HashSet<Vector2i> walkable)
    {
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                if ((x != 0 || y != 0) && !walkable.Contains(new Vector2i(tile.X + x, tile.Y + y)))
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether a crate on a tile hemmed in by something leaves no machine against it and the deck on its sides still
    /// joined to each other.
    /// </summary>
    private bool Harmless(EntityUid grid, MapGridComponent gridComp, Vector2i tile, HashSet<Vector2i> walkable)
    {
        var sides = new List<Vector2i>();
        foreach (var offset in Neighbours)
        {
            var side = tile + offset;
            if (walkable.Contains(side))
                sides.Add(side);
            else if (HasMachine(grid, gridComp, side))
                return false;
        }

        if (sides.Count <= 1)
            return sides.Count == 1;

        // Every side must still reach the first without crossing the tile.
        var reached = new HashSet<Vector2i> { sides[0] };
        var frontier = new Queue<Vector2i>();
        frontier.Enqueue(sides[0]);
        while (frontier.Count > 0 && !sides.TrueForAll(reached.Contains))
        {
            var at = frontier.Dequeue();
            foreach (var offset in Neighbours)
            {
                var next = at + offset;
                if (next != tile && walkable.Contains(next) && reached.Add(next))
                    frontier.Enqueue(next);
            }
        }

        return sides.TrueForAll(reached.Contains);
    }

    /// <summary>Whether a tile holds something anchored and solid that is not a wall or window: a console, a machine, a locker.</summary>
    private bool HasMachine(EntityUid grid, MapGridComponent gridComp, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, gridComp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (_tags.HasAnyTag(uid.Value, WallTag, WindowTag) || !TryComp<FixturesComponent>(uid, out var fixtures))
                continue;

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (fixture.Hard && (fixture.CollisionLayer & (int) CollisionGroup.MobMask) != 0)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Tiles a mob can stand on, whatever the air over them.</summary>
    private HashSet<Vector2i> FreeTiles(EntityUid grid, MapGridComponent gridComp)
    {
        var free = new HashSet<Vector2i>();
        var tiles = _map.GetAllTiles(grid, gridComp);
        while (tiles.MoveNext(out var tile))
        {
            if (IsStandable(grid, tile.Value.GridIndices, gridComp))
                free.Add(tile.Value.GridIndices);
        }

        return free;
    }

    /// <summary>Unobstructed flooring, whatever the air over it.</summary>
    public bool IsStandable(EntityUid grid, Vector2i tile, MapGridComponent? gridComp = null)
    {
        return Resolve(grid, ref gridComp) && _map.TryGetTileRef(grid, gridComp, tile, out var turf)
            && !turf.Tile.IsEmpty && !_turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, gridComp);
    }

    /// <summary>Requires unobstructed flooring and air suitable for crew without sealed internals.</summary>
    public bool IsSafePost(EntityUid grid, Vector2i tile, MapGridComponent? gridComp = null)
    {
        return IsStandable(grid, tile, gridComp) && HasSafeAir(grid, tile);
    }

    /// <summary>Whether the air over a tile can be stood in without a suit, by numob's EVA.</summary>
    private bool HasSafeAir(EntityUid grid, Vector2i tile) => _eva.BreathableAt(grid, tile, 0.1f);

    /// <summary>The free untaken tile nearest to a console within <see cref="StandRadius"/>, the orthogonal ones first.</summary>
    private static bool TryNear(Vector2i tile, HashSet<Vector2i> free, HashSet<Vector2i> taken, out Vector2i found)
    {
        if (TryNeighbour(tile, free, taken, out found))
            return true;

        var best = int.MaxValue;
        for (var x = -StandRadius; x <= StandRadius; x++)
        {
            for (var y = -StandRadius; y <= StandRadius; y++)
            {
                var distance = x * x + y * y;
                var candidate = new Vector2i(tile.X + x, tile.Y + y);
                if (distance == 0 || distance >= best || !free.Contains(candidate) || taken.Contains(candidate))
                    continue;

                best = distance;
                found = candidate;
            }
        }

        return best < int.MaxValue;
    }

    private static bool TryNeighbour(Vector2i tile, HashSet<Vector2i> free, HashSet<Vector2i> taken, out Vector2i found)
    {
        foreach (var dir in Neighbours)
        {
            var candidate = tile + dir;
            if (!free.Contains(candidate) || taken.Contains(candidate))
                continue;

            found = candidate;
            return true;
        }

        found = default;
        return false;
    }

    /// <summary>Free tiles within two of the tile, itself included; 25 is the middle of an open room.</summary>
    private static int Openness(Vector2i tile, HashSet<Vector2i> free)
    {
        var count = 0;
        for (var x = -2; x <= 2; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                if (free.Contains(new Vector2i(tile.X + x, tile.Y + y)))
                    count++;
            }
        }

        return count;
    }

    private static int Chebyshev(Vector2i a, Vector2i b)
    {
        return Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
    }
}

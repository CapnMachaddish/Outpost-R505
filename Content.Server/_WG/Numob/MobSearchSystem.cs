using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Diagnostics.CodeAnalysis;

namespace Content.Server._WG.Numob;

/// <summary>One shared search around the place a hostile was last seen or heard.</summary>
public sealed class MobSearchState
{
    /// <summary>The search's id, stored on each member.</summary>
    public int Id;
    /// <summary>The grid the search is on.</summary>
    public EntityUid Grid;
    /// <summary>The tile the search spreads from.</summary>
    public Vector2i OriginTile;
    /// <summary>Where the hostile was last seen or heard, on <see cref="Grid"/>.</summary>
    public EntityCoordinates Origin;

    /// <summary>Set by a loud alert, which sends more searchers and makes them run.</summary>
    public bool Loud;
    /// <summary>Whether a member has reached the origin.</summary>
    public bool OriginVisited;

    /// <summary>When the search ends and stops taking members.</summary>
    public TimeSpan Until;

    /// <summary>When the search is dropped, after its last member's time ends.</summary>
    public TimeSpan Expires;

    /// <summary>Reachable tiles around the origin with their step count, built on first use.</summary>
    public List<(Vector2i Tile, int Step)>? Field;

    /// <summary>Direction the hostile was moving when it was lost, in the grid's frame, or zero.</summary>
    public System.Numerics.Vector2 Heading;

    /// <summary>Tiles some member has already looked at.</summary>
    public readonly HashSet<Vector2i> Searched = new();
    public readonly List<EntityUid> Members = new();

    /// <summary>The step count of each tile in <see cref="Field"/>, with the origin at 0.</summary>
    public readonly Dictionary<Vector2i, int> Steps = new();

    /// <summary>Door tiles the search area reaches.</summary>
    public readonly List<Vector2i> Exits = new();

    /// <summary>Which holding member watches each door.</summary>
    public readonly Dictionary<Vector2i, EntityUid> ExitClaims = new();
    /// <summary>Doors a member found no route to. Nobody is sent to them again in this search.</summary>
    public readonly HashSet<Vector2i> NoRoute = new();
}

/// <summary>Groups nearby mobs into shared searches, picks who searches or holds, and builds the area.</summary>
public sealed partial class MobSearchSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private NumobSystem _ai = default!;

    private readonly List<Vector2i> _released = new();

    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobMemorySystem _memory = default!;
    [Dependency] private MobHazardSystem _hazard = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly Vector2i[] Directions = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private static readonly TimeSpan EndInterval = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<int, MobSearchState> _searches = new();
    private readonly List<Entity<MobSearchComponent>> _ending = new();
    private int _nextId;
    private TimeSpan _nextEnd;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>Takes awake mobs whose part in a search is over out of it, so asking about a search changes nothing.</summary>
    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (!_ai.Running || now < _nextEnd)
            return;

        _nextEnd = now + EndInterval;
        _ending.Clear();
        var query = EntityQueryEnumerator<MobSearchComponent, ActiveNPCComponent>();
        while (query.MoveNext(out var uid, out var search, out _))
        {
            if (search.Search != 0 && (now >= search.Until || !_searches.ContainsKey(search.Search)))
                _ending.Add((uid, search));
        }

        foreach (var ent in _ending)
        {
            End(ent);
        }
    }

    /// <summary>Adds the mob to a friendly search near the origin, or starts one, and gives it a role.</summary>
    public void Join(Entity<MobSearchComponent> ent, MapCoordinates origin, bool loud)
    {
        var now = _timing.CurTime;
        origin = _memory.SearchOrigin(ent, origin, out var longer);
        if (!_ai.CanReach(ent, origin)
            || !_map.TryFindGridAt(origin, out var gridUid, out var grid)
            || !_ai.IsInsideLeash(ent, gridUid, origin, true))
            return;

        MobSearchState? state = null;
        foreach (var other in _searches.Values)
        {
            if (now >= other.Until
                || other.Grid != gridUid
                || (_ai.ToMap(other.Origin).Position - origin.Position).Length() > ent.Comp.MergeRange
                || other.Members.Count > 0 && other.Members[0] != ent.Owner && !_ai.IsAlly(ent.Owner, other.Members[0]))
                continue;

            state = other;
            break;
        }

        if (state != null && ent.Comp.Search == state.Id && now < ent.Comp.Until)
        {
            state.Loud |= loud;
            return;
        }

        if (state == null)
        {
            Sweep(now);
            state = new MobSearchState
            {
                Id = ++_nextId,
                Grid = gridUid,
                OriginTile = _map.WorldToTile(gridUid, grid, origin.Position),
                Origin = _transform.ToCoordinates(gridUid, origin),
                Until = now + TimeSpan.FromSeconds(
                    longer * _random.NextFloat(ent.Comp.DurationMin, ent.Comp.DurationMax)),
            };
            state.Expires = state.Until;
            if (TryComp<MobSensesComponent>(ent, out var senses) && (now - senses.LostAt).TotalSeconds <= ent.Comp.HeadingMemory)
                state.Heading = _ai.AnchorDirection(state.Origin, _ai.ToWorldDirection(senses.LostPosition, senses.LostHeading));

            _searches[state.Id] = state;
            _bark.TryBark(ent, MobBarkKind.Search);
        }

        state.Loud |= loud;

        // Dead members never call End, so drop them here before they stretch the stagger.
        state.Members.RemoveAll(member => member != ent.Owner && !_mobState.IsAlive(member));
        var searchers = 0;
        foreach (var member in state.Members)
        {
            if (member != ent.Owner
                && TryComp<MobSearchComponent>(member, out var other)
                && other.Search == state.Id
                && other.Role == MobSearchRole.Search
                && now < other.Until)
                searchers++;
        }

        if (ent.Comp.Search != state.Id && _searches.TryGetValue(ent.Comp.Search, out var old))
            old.Members.Remove(ent);

        if (!state.Members.Contains(ent))
            state.Members.Add(ent);

        ent.Comp.Search = state.Id;
        ent.Comp.Role = searchers < (state.Loud ? ent.Comp.SearchersLoud : ent.Comp.SearchersQuiet) && !_squad.NeedsRest(ent)
            ? MobSearchRole.Search
            : MobSearchRole.Hold;
        ent.Comp.Walking = ent.Comp.Role == MobSearchRole.Search && !state.Loud;
        ent.Comp.Until = state.Until + ent.Comp.Stagger * (state.Members.Count - 1);
        if (ent.Comp.Until > state.Expires)
            state.Expires = ent.Comp.Until;

        _ai.Log(ent, ent.Comp.Role == MobSearchRole.Search ? MobDecisionKind.SearchJoin : MobDecisionKind.HoldJoin, origin, state.Id);
    }

    /// <summary>Gets the mob's current search while its part in it lasts. The update ends a part that is over.</summary>
    public bool TryGetSearch(Entity<MobSearchComponent> ent, [NotNullWhen(true)] out MobSearchState? state)
    {
        state = null;
        return ent.Comp.Search != 0
            && _timing.CurTime < ent.Comp.Until
            && _searches.TryGetValue(ent.Comp.Search, out state);
    }

    /// <summary>Takes the mob out of its search.</summary>
    public void End(Entity<MobSearchComponent> ent)
    {
        if (ent.Comp.Search == 0)
            return;

        if (ent.Comp.Role == MobSearchRole.Search)
            _bark.TryBark(ent, MobBarkKind.Clear);

        _memory.Lost(ent);
        _ai.Log(ent, MobDecisionKind.SearchEnd, null, ent.Comp.Search);
        if (_searches.TryGetValue(ent.Comp.Search, out var state))
            state.Members.Remove(ent);

        ent.Comp.Search = 0;
        ent.Comp.Role = MobSearchRole.None;
        ent.Comp.Walking = false;
        Sweep(_timing.CurTime);
    }

    /// <summary>Gets the search's reachable tiles with their step count, flood filling them on first call.</summary>
    public List<(Vector2i Tile, int Step)> GetField(MobSearchState state, Entity<MobSearchComponent> ent)
    {
        if (state.Field != null)
            return state.Field;

        var field = new List<(Vector2i Tile, int Step)>();
        state.Field = field;
        state.Steps[state.OriginTile] = 0;
        if (!TryComp<MapGridComponent>(state.Grid, out var grid))
            return field;

        var doors = HasComp<MobDoorUseComponent>(ent);
        var visited = new HashSet<Vector2i> { state.OriginTile };
        var frontier = new List<Vector2i> { state.OriginTile };
        var next = new List<Vector2i>();
        var held = new List<Vector2i>();
        for (var step = 1; step <= ent.Comp.Steps && frontier.Count > 0; step++)
        {
            next.Clear();
            held.Clear();
            foreach (var tile in frontier)
            {
                // Tiles past the cap wait for the next step, so a wide hall is still reached on every side.
                if (next.Count >= ent.Comp.TilesPerStep)
                {
                    held.Add(tile);
                    continue;
                }

                foreach (var direction in Directions)
                {
                    var neighbour = tile + direction;
                    if (!visited.Add(neighbour)
                        || _pathfinding.GetPoly(_map.GridTileToLocal(state.Grid, grid, neighbour)) is not { } poly)
                        continue;

                    if ((poly.Data.Flags & PathfindingBreadcrumbFlag.Door) != 0
                        || HasOpenDoor(state.Grid, grid, neighbour))
                        state.Exits.Add(neighbour);

                    if (!poly.Data.IsFreeSpace
                            && (!doors || poly.Data.Flags != PathfindingBreadcrumbFlag.Door
                                || !poly.Data.Damage.Equals(0f))
                        || _hazard.IsHazard(ent.Owner, state.Grid, neighbour))
                        continue;

                    next.Add(neighbour);
                    field.Add((neighbour, step));
                    state.Steps[neighbour] = step;
                }
            }

            frontier.Clear();
            frontier.AddRange(held);
            frontier.AddRange(next);
        }

        return field;
    }

    /// <summary>Whether a door stands on the tile. An open one has no pathfinding door flag.</summary>
    private bool HasOpenDoor(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DoorComponent>(uid))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gives a holding member the nearest door of the search area that no other member watches, and a tile to
    /// watch it from, a few tiles back on the side the search started.
    /// </summary>
    public bool TryCoverExit(MobSearchState state, Entity<MobSearchComponent> ent, Vector2i from, out Vector2i door,
        out Vector2i stand)
    {
        door = default;
        stand = default;
        GetField(state, ent);
        // The doors are those the search area reaches. A mob the area does not reach cannot get to them.
        if (!state.Steps.ContainsKey(from))
            return false;

        var best = int.MaxValue;
        var found = false;
        foreach (var exit in state.Exits)
        {
            if (state.NoRoute.Contains(exit))
                continue;

            if (state.ExitClaims.TryGetValue(exit, out var holder)
                && holder != ent.Owner
                && _mobState.IsAlive(holder)
                && TryComp<MobSearchComponent>(holder, out var other)
                && other.Search == state.Id
                && other.Role == MobSearchRole.Hold)
                continue;

            var offset = exit - from;
            var distance = offset.X * offset.X + offset.Y * offset.Y;
            if (distance >= best || !TryStandBy(state, exit, ent.Comp.HoldBack, out var spot))
                continue;

            best = distance;
            door = exit;
            stand = spot;
            found = true;
        }

        if (!found)
            return false;

        _released.Clear();
        foreach (var (exit, holder) in state.ExitClaims)
        {
            if (holder == ent.Owner && exit != door)
                _released.Add(exit);
        }

        foreach (var exit in _released)
        {
            state.ExitClaims.Remove(exit);
        }

        state.ExitClaims[door] = ent;
        return true;
    }

    /// <summary>
    /// A tile of the search area up to <paramref name="back"/> tiles straight out from the door, on the side the
    /// search reached the door from.
    /// </summary>
    private static bool TryStandBy(MobSearchState state, Vector2i door, int back, out Vector2i stand)
    {
        stand = default;
        var side = Vector2i.Zero;
        var fewest = int.MaxValue;
        foreach (var direction in Directions)
        {
            if (!state.Steps.TryGetValue(door + direction, out var step) || step >= fewest)
                continue;

            fewest = step;
            side = direction;
        }

        if (side == Vector2i.Zero)
            return false;

        stand = door + side;
        for (var steps = 2; steps <= back && state.Steps.ContainsKey(door + side * steps); steps++)
        {
            stand = door + side * steps;
        }

        return true;
    }

    /// <summary>Marks the tile and its eight neighbours as searched.</summary>
    public void MarkSeen(MobSearchState state, Vector2i tile)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                state.Searched.Add(tile + new Vector2i(dx, dy));
            }
        }
    }

    /// <summary>Drops expired searches.</summary>
    private void Sweep(TimeSpan now)
    {
        foreach (var (id, state) in _searches)
        {
            if (now >= state.Expires)
                _searches.Remove(id);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _searches.Clear();
    }
}

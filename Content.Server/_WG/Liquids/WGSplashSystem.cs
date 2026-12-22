using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Fluids.Components;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Nutrition.EntitySystems;
using Content.Server._WG.Wolfmed.Medical;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>One grid-local distribution path for directed pours, mist and impacts.</summary>
public sealed partial class WGSplashSystem : EntitySystem
{
    [Dependency] private SpraySystem _sprays = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private WGCoatingSystem _coats = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IAdminLogManager _logs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private IGameTiming _time = default!;

    private readonly record struct Film(EntityUid Grid, Vector2i Cell);
    private readonly Dictionary<Film, (Solution Liquid, TimeSpan Until)> _films = new();
    private TimeSpan _next;
    private const int FilmLimit = 512;
    private const int RetainedBursts = 4;
    private readonly Stack<Burst> _bursts = new();
    private readonly Burst _marks = new();
    private const int BarrierMask = (int) (CollisionGroup.Impassable | CollisionGroup.InteractImpassable);
    private readonly HashSet<EntityUid> _obstacles = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TileChangedEvent>(OnTiles);
        SubscribeLocalEvent<SprayComponent, UseInHandEvent>(OnUseInHand,
            before: [typeof(DrinkSystem)], after: [typeof(WolfmedAntisepticSpraySystem)]);
    }

    /// <summary>Only ordinary bottles double as drinks. Leave safety toggles and special nozzles alone.</summary>
    public bool IsBottle(Entity<SprayComponent> ent) =>
        ent.Comp.SprayedPrototype.Id is "Vapor" or "BigVapor" && HasComp<DrinkComponent>(ent);

    private void OnUseInHand(Entity<SprayComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !IsBottle(ent))
            return;

        args.Handled = true;
        args.ApplyDelay = false;
        _sprays.Spray(ent, args.User, _transform.GetMapCoordinates(args.User));
    }

    /// <summary>Apply a measured touch dose once, including a deliberate point-blank spray.</summary>
    public void Contact(EntityUid? user, EntityUid target, Solution dose, EntityUid? impact = null)
    {
        if (user is { } actor)
            _logs.Add(LogType.Landed, $"{ToPrettyString(actor):user} splashed {SharedSolutionContainerSystem.ToPrettyString(dose):solution} onto {ToPrettyString(target):target}");
        _reactive.DoEntityReaction(target, dose, ReactionMethod.Touch);
        if (impact is { } source && !TerminatingOrDeleted(target))
            _coats.MarkAcidImpact(target, source);
    }

    /// <summary>Combine residue with a new deposit without repeating its tile reactions.</summary>
    public void CollectFilm(TileRef tile, Solution deposit)
    {
        if (_films.Count > 0 && _films.Remove(new Film(tile.GridUid, tile.GridIndices), out var prior) &&
            prior.Until > _time.CurTime)
            deposit.AddSolution(prior.Liquid, _proto);
    }

    /// <summary>Keep small water and cleaner drops below the slip threshold until they evaporate.</summary>
    private bool HoldMist(TileRef tile, Solution part)
    {
        if (part.Contents.Count != 1 || part.Contents[0].Reagent.Prototype is not ("Water" or "SpaceCleaner"))
            return false;

        CollectFilm(tile, part);
        if (part.Volume > 6 || _films.Count >= FilmLimit)
            return false;

        _films[new Film(tile.GridUid, tile.GridIndices)] = (part, _time.CurTime + TimeSpan.FromSeconds(12));
        return true;
    }

    /// <summary>Amount still present as mist residue before evaporation or promotion to a puddle.</summary>
    public FixedPoint2 FilmVolume(EntityUid grid, Vector2i cell) =>
        _films.TryGetValue(new Film(grid, cell), out var film) ? film.Liquid.Volume : FixedPoint2.Zero;

    private void OnTiles(ref TileChangedEvent ev)
    {
        if (_films.Count == 0)
            return;
        foreach (var tile in ev.Changes)
        {
            if (!tile.OldTile.IsEmpty && tile.OldTile.TypeId != tile.NewTile.TypeId)
                _films.Remove(new Film(ev.Entity, tile.GridIndices));
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_films.Count == 0 || _next > _time.CurTime)
            return;
        _next = _time.CurTime + TimeSpan.FromSeconds(1);
        foreach (var (key, film) in _films)
        {
            if (film.Until <= _time.CurTime || TerminatingOrDeleted(key.Grid))
                _films.Remove(key);
        }
    }

    /// <summary>Reactions can themselves break another container, so each burst owns its work buffers.</summary>
    private sealed class Burst
    {
        public readonly Dictionary<Vector2i, int> Cells = new();
        public readonly HashSet<Vector2i> Traversed = new();
        public readonly HashSet<Vector2i> Blocked = new();
        public readonly Dictionary<Vector2i, int> Impacts = new();
        public int Rays;
        public float Reach;
        public readonly HashSet<EntityUid> Nearby = new();
        public readonly List<EntityUid> Targets = new();
        public readonly List<Vector2> Ends = new();
        public FixedPoint2? ContactLimit;
        public bool Projected;
        public EntityUid? Direct;
        public Vector2i? Wall;
        public int Weight;

        internal void Reset()
        {
            Cells.Clear();
            Traversed.Clear();
            Blocked.Clear();
            Impacts.Clear();
            Nearby.Clear();
            Targets.Clear();
            Ends.Clear();
            Projected = false;
            Direct = null;
            Wall = null;
            ContactLimit = null;
            Weight = Rays = 0;
            Reach = 0f;
        }
    }

    private Burst Rent() => _bursts.TryPop(out var free) ? free : new Burst();

    private void Return(Burst burst)
    {
        if (_bursts.Count >= RetainedBursts)
            return;
        burst.Reset();
        _bursts.Push(burst);
    }

    /// <summary>Consume one configured dose, including the last fractional spray, after safety and cooldown checks.</summary>
    public bool TryFan(EntityUid user, Entity<SolutionComponent> source, FixedPoint2 amount,
        Vector2 direction, float range, float spread, bool mist, FixedPoint2? contactLimit = null, bool extinguisher = false)
    {
        var xform = Transform(user);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map) ||
            !float.IsFinite(direction.LengthSquared()) || direction.LengthSquared() < 0.00001f || amount <= 0 ||
            !_turf.TryGetTileRef(xform.Coordinates, out var floor) || floor.Value.Tile.IsEmpty || _turf.IsSpace(floor.Value))
            return false;

        var start = _map.WorldToLocal(grid, map, _transform.GetWorldPosition(xform)) / map.TileSize;
        var axis = (-_transform.GetWorldRotation(grid)).RotateVec(direction.Normalized());
        var burst = Rent();
        burst.ContactLimit = contactLimit;
        var count = spread <= 0 ? 1 : 5;
        for (var i = 0; i < count; i++)
        {
            var turn = count == 1 ? 0f : spread * (i / (float) (count - 1) - 0.5f);
            Trace((grid, map), burst, start, Angle.FromDegrees(turn).RotateVec(axis) * Math.Clamp(range, 0.2f, 6f),
                mist, i == count / 2 ? 3 : 1);
        }

        if (burst.Traversed.Count == 0 && burst.Impacts.Count == 0)
            burst.Traversed.Add(start.Floored());
        var liquid = _solutions.SplitSolution(source, amount);
        var cooling = extinguisher ? liquid.GetTotalPrototypeQuantity("Water").Float() : 0f;
        if (cooling > 0f && !burst.Traversed.Contains(start.Floored()))
            FindTileFires((grid, map), burst, start.Floored());
        Distribute((grid, map), burst, start, user, user, liquid, mist, !mist, out _, cooling);
        Return(burst);
        return true;
    }

    /// <summary>Reserve the centre for the main spill. The incoming velocity biases the surrounding splash.</summary>
    public bool TryImpact(EntityUid source, EntityCoordinates coordinates, Solution liquid, EntityUid? user,
        bool sound, out EntityUid puddle, out bool created, bool projected = false, EntityUid? direct = null)
    {
        puddle = EntityUid.Invalid;
        created = false;
        if (!_turf.TryGetTileRef(coordinates, out var tile) || tile.Value.Tile.IsEmpty || _turf.IsSpace(tile.Value) ||
            !TryComp<MapGridComponent>(tile.Value.GridUid, out var map))
            return false;
        var grid = tile.Value.GridUid;
        var at = tile.Value.GridIndices;
        var start = _map.WorldToLocal(grid, map, _transform.ToMapCoordinates(coordinates).Position) / map.TileSize;
        var burst = Rent();
        burst.Projected = projected;
        burst.Direct = direct;
        burst.Traversed.Add(at);
        Add(burst, at, 12);
        var bias = Vector2.Zero;
        if (!projected && TryComp<PhysicsComponent>(source, out var body) && body.LinearVelocity.LengthSquared() > 0.1f)
        {
            var velocity = (-_transform.GetWorldRotation(grid)).RotateVec(body.LinearVelocity);
            bias = velocity.Normalized() * Math.Min(0.65f, velocity.Length() / 12f);
        }
        var radius = projected ? 1f : Math.Clamp(MathF.Sqrt(liquid.Volume.Float()) * 0.14f, 0.6f, 1.65f);
        var paths = Blocked((grid, map), at) ? 0 : 8;
        for (var i = 0; i < paths; i++)
        {
            var dir = Angle.FromDegrees(i * 45).ToVec();
            Trace((grid, map), burst, start, dir * radius * (1f + Vector2.Dot(bias, dir)), false, 1);
        }

        created = Distribute((grid, map), burst, start, source, user, liquid, false, sound, out puddle);
        Return(burst);
        return true;
    }

    private static void Add(Burst burst, Vector2i cell, int weight)
    {
        burst.Cells[cell] = burst.Cells.GetValueOrDefault(cell) + weight;
        burst.Weight += weight;
    }

    /// <summary>Stop at closed corners as well as solid tiles. Count the last reachable tile as runoff.</summary>
    private Vector2i Trace(Entity<MapGridComponent> grid, Burst burst, Vector2 origin, Vector2 offset, bool mist, int weight)
    {
        burst.Wall = null;
        var cell = origin.Floored();
        var end = origin;
        var steps = (int) MathF.Ceiling(offset.Length() * 8);
        for (var i = 1; i <= steps; i++)
        {
            var point = origin + offset * (i / (float) steps);
            var next = point.Floored();
            if (next != cell)
            {
                if (next.X != cell.X && next.Y != cell.Y &&
                    (!Open(grid, burst, new Vector2i(next.X, cell.Y), true) ||
                     !Open(grid, burst, new Vector2i(cell.X, next.Y), true)) ||
                    !Open(grid, burst, next))
                    break;
                cell = next;
                burst.Traversed.Add(cell);
                if (mist)
                    Add(burst, cell, weight);
            }
            end = point;
        }
        if (weight == 0)
            burst.Reach = burst.Wall == null ? offset.Length() : (end - origin).Length();
        if (weight > 0)
        {
            burst.Rays += weight;
            if (burst.Wall is { } wall)
                burst.Impacts[wall] = burst.Impacts.GetValueOrDefault(wall) + weight;
            // Projector droplets touch nearby targets, but runoff stays on the landing tile.
            if (!burst.Projected)
                Add(burst, cell, weight);
            burst.Ends.Add(end * grid.Comp.TileSize);
        }
        return cell;
    }

    private bool Open(Entity<MapGridComponent> grid, Burst burst, Vector2i at, bool corner = false)
    {
        if (burst.Blocked.Contains(at))
        {
            burst.Wall = at;
            return false;
        }
        if (burst.Traversed.Contains(at))
            return true;
        if (!_map.TryGetTileRef(grid, grid.Comp, at, out var tile) || tile.Tile.IsEmpty || _turf.IsSpace(tile))
            return corner;
        if (!Blocked(grid, at))
            return true;
        burst.Wall = at;
        burst.Blocked.Add(at);
        return false;
    }

    /// <summary>Trace an existing cosmetic spray without consuming chemicals or spawning another effect.</summary>
    public (Vector2i Landing, bool Wall, float Reach, Vector2 Wings) StainLine(Entity<MapGridComponent> grid, EntityUid source,
        Vector2 origin, Vector2 offset, Color tint, WGFinish finish, float coverage, bool slash = false)
    {
        // Cosmetic contacts cannot trigger chemical reactions, so this path can reuse its buffers.
        _marks.Reset();
        var last = Trace(grid, _marks, origin, offset, false, 0);
        var wall = _marks.Wall;
        var reach = _marks.Reach;
        var wings = Vector2.Zero;
        // Share the target set so a slash can catch someone to the side only once.
        if (slash)
        {
            Trace(grid, _marks, origin, Angle.FromDegrees(-32).RotateVec(offset) * 0.75f, false, 0);
            wings.X = _marks.Reach;
            Trace(grid, _marks, origin, Angle.FromDegrees(32).RotateVec(offset) * 0.75f, false, 0);
            wings.Y = _marks.Reach;
        }
        FindTargets(grid, _marks, source);
        foreach (var uid in _marks.Targets)
            _coats.Stain(uid, tint, finish, coverage);
        return (wall ?? last, wall != null, reach, wings);
    }

    /// <summary>Closed doors block interaction even when they are transparent or unwelded.</summary>
    private bool Barrier(EntityUid uid)
    {
        if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide ||
            (body.CollisionLayer & BarrierMask) == 0 || !TryComp<FixturesComponent>(uid, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && (fixture.CollisionLayer & BarrierMask) != 0)
                return true;
        }
        return false;
    }

    /// <summary>Use the grid-local lookup buffer for each newly visited cell, including moving obstacles.</summary>
    private bool Blocked(Entity<MapGridComponent> grid, Vector2i cell)
    {
        _obstacles.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, cell, _obstacles, -0.025f * grid.Comp.TileSize,
            LookupFlags.Dynamic | LookupFlags.Static, grid.Comp);
        foreach (var uid in _obstacles)
        {
            if (Barrier(uid))
                return true;
        }
        return false;
    }

    /// <summary>Resolve the actual solid face for both chemical spray and blood.</summary>
    public EntityUid? Blocker(Entity<MapGridComponent> grid, Vector2i cell)
    {
        foreach (var uid in _map.GetAnchoredEntities(grid.Owner, grid.Comp, cell))
        {
            if (Barrier(uid) && _coats.CanCoat(uid))
                return uid;
        }
        return null;
    }

    /// <summary>
    /// Tile fires have only a sensor fixture. Keep unrelated triggers out of the dose split. Embers have lost their
    /// tile fire component but still burn.
    /// </summary>
    private void FindTileFires(Entity<MapGridComponent> grid, Burst burst, Vector2i cell)
    {
        foreach (var anchored in _map.GetAnchoredEntities(grid.Owner, grid.Comp, cell))
        {
            if (TryComp<FlammableComponent>(anchored, out var fire) && fire.OnFire)
                burst.Nearby.Add(anchored);
        }
    }

    private void FindTargets(Entity<MapGridComponent> grid, Burst burst, EntityUid source)
    {
        // Inset the tile to avoid touching a wall on the far side of a shared edge.
        foreach (var cell in burst.Traversed)
        {
            _lookup.GetLocalEntitiesIntersecting(grid, cell, burst.Nearby, -0.02f,
                LookupFlags.Uncontained & ~LookupFlags.Sensors, grid.Comp);
            FindTileFires(grid, burst, cell);
        }
        foreach (var uid in burst.Nearby)
        {
            if (uid == source || uid == burst.Direct || TerminatingOrDeleted(uid) || !HasComp<ReactiveComponent>(uid) && !_coats.CanCoat(uid))
                continue;
            if (Transform(uid).GridUid == grid.Owner)
                burst.Targets.Add(uid);
        }
    }

    /// <summary>Reserve equal contact shares before any reactions. Integer residuals always reach the floor.</summary>
    private bool Distribute(Entity<MapGridComponent> grid, Burst burst, Vector2 start, EntityUid source,
        EntityUid? user, Solution liquid, bool mist, bool sound, out EntityUid puddle, float cooling = 0f)
    {
        puddle = EntityUid.Invalid;
        if (liquid.Volume <= 0)
            return false;

        var color = liquid.GetColor(_proto).WithAlpha(1f);
        RaiseNetworkEvent(new WGSplashEvent
        {
            Grid = GetNetEntity(grid),
            Origin = start * grid.Comp.TileSize,
            Ends = burst.Ends.ToArray(),
            Tint = color,
            Mist = mist,
        }, Filter.Pvs(source));

        FindTargets(grid, burst, source);
        if (burst.Targets.Count > 0)
        {
            var share = FixedPoint2.Min(20, FixedPoint2.FromCents(liquid.Volume.Value /
                (burst.Targets.Count * (mist ? 2 : 3))));
            if (burst.ContactLimit is { } limit)
                share = FixedPoint2.Min(share, FixedPoint2.FromCents(limit.Value / burst.Targets.Count));
            foreach (var target in burst.Targets)
            {
                if (share > 0 && !TerminatingOrDeleted(target))
                    Contact(user, target, liquid.SplitSolution(share), burst.Projected ? source : null);
                // Pressurized mist cools each flame it crosses. Only the deposited liquid splits between targets.
                if (cooling > 0f && !TerminatingOrDeleted(target) &&
                    TryComp<FlammableComponent>(target, out var fire) && fire.OnFire && fire.CanExtinguish)
                {
                    var extinguish = new ExtinguishEvent { FireStacksAdjustment = -cooling };
                    RaiseLocalEvent(target, ref extinguish);
                }
            }
        }

        // Each blocking cell receives at most a quarter of its rays' remaining share.
        var budget = liquid.Volume.Value;
        foreach (var (cell, weight) in burst.Impacts)
        {
            var dose = FixedPoint2.FromCents((int) ((long) budget * weight / (4 * burst.Rays)));
            if (dose <= 0)
                continue;
            if (Blocker(grid, cell) is not { } uid)
                continue;
            if (uid == burst.Direct)
            {
                // It took its share of the liquid when it was struck, which didn't wash it.
                WashWall(grid, cell, liquid.Clone().SplitSolution(dose).Contents.ToArray());
                continue;
            }
            var side = start - ((Vector2) cell + new Vector2(0.5f));
            var hit = liquid.SplitSolution(dose);
            var wash = hit.Contents.ToArray();
            Contact(user, uid, hit, burst.Projected ? source : null);
            WashWall(grid, cell, wash);
            if (!TerminatingOrDeleted(uid) && side.LengthSquared() > 0.001f)
                _coats.Face(uid, side.Normalized());
        }

        // A hit can react on many tiles. Only the largest dry landing needs a new runoff puddle.
        Solution? runoff = null;
        var landing = default(TileRef);
        var largest = 0;
        var remaining = burst.Weight;
        foreach (var (cell, weight) in burst.Cells)
        {
            var amount = FixedPoint2.FromCents((int) ((long) liquid.Volume.Value * weight / remaining));
            remaining -= weight;
            if (amount <= 0 || !_map.TryGetTileRef(grid, grid.Comp, cell, out var tile))
                continue;
            var part = liquid.SplitSolution(amount);
            if (_turf.GetContentTileDefinition(tile) is { WGLiquidDepth: > 0 } or { WGBedDepth: > 0 } or { WGBasinDepth: > 0 } ||
                _puddles.TryGetPuddle(tile, out _))
            {
                if (_puddles.TrySpillAt(tile, part, out var existing, sound))
                {
                    if (!puddle.IsValid())
                        puddle = existing;
                    sound = false;
                }
                continue;
            }

            _puddles.DoTileReactions(tile, part);
            if (part.Volume == 0 || mist && HoldMist(tile, part))
                continue;
            if (weight > largest)
            {
                largest = weight;
                landing = tile;
            }
            if (runoff == null)
                runoff = part;
            else
                runoff.AddSolution(part, _proto);
        }
        if (runoff != null && _puddles.TrySpillAt(landing, runoff, out var deposited, sound, tileReact: false))
            puddle = deposited;
        return puddle.IsValid();
    }
}

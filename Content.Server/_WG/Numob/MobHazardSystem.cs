using System.Collections.Concurrent;
using Content.Server._WG.Numob.Ship;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.NPC.Pathfinding;
using Content.Server.Shuttles.Components;
using Content.Server.Temperature.Components;
using Content.Server.Tiles;
using Content.Shared._ES.TileFires;
using Content.Shared.Atmos;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Temperature;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Tells a mob which tiles would hurt it, from hazard entities, bad air and recent hurt.</summary>
public sealed partial class MobHazardSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BarotraumaSystem _barotrauma = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private MobEvaGearSystem _gear = default!;
    [Dependency] private MobDoorSystem _doors = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private SharedInternalsSystem _internals = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The set the pathfinder routes round.</summary>
    public static readonly ProtoId<MobHazardSetPrototype> DefaultSet = "Default";

    private static readonly TimeSpan LearnedMemory = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(5);
    private const int LearnedCap = 64;
    private const float MinMoles = 1f;

    /// <summary>Other gases, in kPa, past which air is foul for a mob with no <see cref="MobEvaComponent"/> of its own.</summary>
    private const float DefaultFoulAir = 1f;

    /// <summary>The share of heat or fire that clothing may let through and still count as protection against it.</summary>
    private const float Insulated = 0.2f;

    private readonly ConcurrentDictionary<ProtoId<MobHazardSetPrototype>, ComponentRegistration[]> _sets = new();

    /// <summary>Tiles mobs were hurt on with no attacker, per grid: until when, and what hurt there.</summary>
    private readonly Dictionary<EntityUid, Dictionary<Vector2i, (TimeSpan Until, MobHurtKind Kinds)>> _learned = new();

    /// <summary>When each grid last took a hit that marked tiles under fire.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _gunfire = new();
    private readonly ConcurrentDictionary<string, bool> _hazardPrototypes = new();
    private EntityQuery<MetaDataComponent> _metaQuery;
    private readonly List<EntityUid> _emptyGrids = new();
    private readonly List<Vector2i> _expired = new();
    private TimeSpan _nextSweep;

    /// <summary>How long a tile answer holds. A new fire or spill is noticed this much later at most.</summary>
    private static readonly TimeSpan TileMemory = TimeSpan.FromSeconds(0.25);

    /// <summary>Most tile answers kept before the cache starts over early.</summary>
    private const int TileCap = 32768;

    /// <summary>
    /// Recent tile answers per mob and grid, so a cover search, its wider second pass, the path checks after it and
    /// every steering step ask the atmosphere and the anchored entities about each tile once per
    /// <see cref="TileMemory"/>.
    /// </summary>
    private readonly Dictionary<(EntityUid Mob, EntityUid Grid, Vector2i Tile), bool> _tileCache = new();

    /// <summary>Recent answers to whether a hazard entity of the set is anchored on the tile, shared by all mobs.</summary>
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile, ProtoId<MobHazardSetPrototype> Set), bool> _anchoredCache = new();

    /// <summary>This tick's air on each asking mob's own tile, which every bad-air check compares against.</summary>
    private readonly Dictionary<EntityUid, GasMixture?> _ownAir = new();

    private TimeSpan _cacheUntil;
    private GameTick _airTick;

    public override void Initialize()
    {
        base.Initialize();

        _metaQuery = GetEntityQuery<MetaDataComponent>();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        InitializeExplosives();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        UpdateExplosives(now);
        if (now < _nextSweep || _learned.Count == 0)
            return;

        _nextSweep = now + SweepEvery;
        _emptyGrids.Clear();
        foreach (var (grid, tiles) in _learned)
        {
            _expired.Clear();
            foreach (var (tile, learned) in tiles)
            {
                if (now >= learned.Until)
                    _expired.Add(tile);
            }

            foreach (var tile in _expired)
            {
                tiles.Remove(tile);
            }

            if (tiles.Count == 0 || TerminatingOrDeleted(grid))
                _emptyGrids.Add(grid);
        }

        foreach (var grid in _emptyGrids)
        {
            _learned.Remove(grid);
            _gunfire.Remove(grid);
        }
    }

    /// <summary>Whether the entity is a hazard in the default set, for the pathfinder.</summary>
    public bool IsHazardEntity(EntityUid uid)
    {
        // The navmesh build asks this for every entity in a chunk, from several threads, so it is kept per prototype.
        if (!_metaQuery.TryGetComponent(uid, out var meta) || meta.EntityPrototype is not { } prototype)
            return Matches(uid, DefaultSet);

        if (_hazardPrototypes.TryGetValue(prototype.ID, out var known))
            return known;

        known = Matches(uid, DefaultSet);
        _hazardPrototypes[prototype.ID] = known;
        return known;
    }

    /// <summary>Whether the tile would hurt the mob. Answers hold for up to <see cref="TileMemory"/>.</summary>
    public bool IsHazard(Entity<MobHazardComponent?> mob, EntityUid grid, Vector2i tile)
    {
        if (!Resolve(mob, ref mob.Comp, false) || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        return IsHazard((mob.Owner, mob.Comp), grid, gridComp, tile);
    }

    private bool IsHazard(Entity<MobHazardComponent> mob, EntityUid grid, MapGridComponent gridComp, Vector2i tile)
    {
        FreshCache();
        var key = (mob.Owner, grid, tile);
        if (_tileCache.TryGetValue(key, out var cached))
            return cached;

        var hazard = TileHurts(mob, grid, gridComp, tile);
        if (_tileCache.Count >= TileCap)
            _tileCache.Clear();

        _tileCache[key] = hazard;
        return hazard;
    }

    /// <summary>Learned hurt the mob is not protected against, a hazard entity anchored on the tile, or harmful air.</summary>
    private bool TileHurts(Entity<MobHazardComponent> mob, EntityUid grid, MapGridComponent gridComp, Vector2i tile)
    {
        return HurtReason(mob, grid, gridComp, tile, null, out _) != TileHurt.None;
    }

    /// <summary>Which check makes the tile hurt the mob, the first that does in the order the checks run.</summary>
    /// <param name="braves">What fire the mob braves, raised here only once the learned check fails when null.</param>
    /// <param name="learnedKinds">The learned hurt, for <see cref="TileHurt.Learned"/>.</param>
    private TileHurt HurtReason(Entity<MobHazardComponent> mob, EntityUid grid, MapGridComponent gridComp,
        Vector2i tile, MobBravesFireEvent? braves, out MobHurtKind learnedKinds)
    {
        learnedKinds = MobHurtKind.None;
        if (_learned.TryGetValue(grid, out var tiles)
            && tiles.TryGetValue(tile, out var learned)
            && _timing.CurTime < learned.Until
            && !Protected(mob, learned.Kinds, grid, tile))
        {
            learnedKinds = learned.Kinds;
            return TileHurt.Learned;
        }

        var bravery = braves ?? BravesFire(mob);
        if (InBlast(mob.Comp, grid, tile))
            return TileHurt.Blast;

        if (HasHazardEntity(grid, gridComp, tile, mob.Comp.Set) && !(bravery.Fire && HasTileFire(grid, gridComp, tile)))
            return TileHurt.HazardEntity;

        return HarmfulAir(mob, grid, tile, bravery) ? TileHurt.Air : TileHurt.None;
    }

    private enum TileHurt : byte
    {
        None,
        Learned,
        Blast,
        HazardEntity,
        Air,
    }

    /// <summary>Which check makes the tile a hazard for the mob, for the trace. Empty when none does.</summary>
    public string Explain(Entity<MobHazardComponent?> mob, EntityCoordinates coordinates)
    {
        if (!Resolve(mob, ref mob.Comp, false)
            || _transform.GetGrid(coordinates) is not { } grid
            || !TryComp<MapGridComponent>(grid, out var gridComp))
            return string.Empty;

        var tile = _map.CoordinatesToTile(grid, gridComp, coordinates);
        var braves = BravesFire(mob);
        var why = braves.Fire ? "braves fire" : braves.Smoke ? "braves smoke" : "no bravery";
        var reason = HurtReason((mob.Owner, mob.Comp), grid, gridComp, tile, braves, out var kinds);
        return reason switch
        {
            TileHurt.Learned => $"{why}, learned {kinds}",
            TileHurt.Blast => $"{why}, blast",
            TileHurt.HazardEntity => $"{why}, hazard entity",
            // A gas fire is named over the air, whether or not the air itself hurts.
            _ when _atmos.IsHotspotActive(grid, tile) => $"{why}, gas fire",
            TileHurt.Air => $"{why}, air",
            _ => string.Empty,
        };
    }

    /// <summary>What of a tile fire the mob chances for now (<see cref="MobBravesFireEvent"/>).</summary>
    private MobBravesFireEvent BravesFire(EntityUid mob)
    {
        var braves = new MobBravesFireEvent();
        RaiseLocalEvent(mob, ref braves);
        return braves;
    }

    /// <summary>
    /// Whether the mob is protected against every kind of hurt learned on the tile, so it need not avoid it: a suit
    /// against pressure, insulation or immunity against heat and cold, internals or not breathing against foul air.
    /// Hurt of another kind holds for every mob.
    /// </summary>
    public bool Protected(EntityUid mob, MobHurtKind kinds, EntityUid grid, Vector2i tile)
    {
        if (kinds == MobHurtKind.None || (kinds & MobHurtKind.Other) != 0)
            return false;

        if ((kinds & MobHurtKind.Gunfire) != 0)
        {
            var braves = new MobBravesGunfireEvent();
            RaiseLocalEvent(mob, ref braves);
            if (!braves.Braves)
                return false;
        }

        if ((kinds & MobHurtKind.Pressure) != 0 && TryComp<BarotraumaComponent>(mob, out var barotrauma)
            && !HasComp<PressureImmunityComponent>(mob)
            && HurtsAt(mob, barotrauma, _atmos.GetTileMixture(grid, null, tile)?.Pressure ?? 0f))
            return false;

        // Burns, heat and smoke learned where no gas burns don't hold back a mob that braves them.
        var bravesFire = (kinds & (MobHurtKind.Heat | MobHurtKind.Fire | MobHurtKind.ToxicAir)) != 0
                         && !_atmos.IsHotspotActive(grid, tile)
            ? BravesFire(mob)
            : default;
        var temperature = HasComp<TemperatureComponent>(mob);
        if ((kinds & MobHurtKind.Heat) != 0 && temperature && !bravesFire.Smoke && !Insulates(mob, 1f))
            return false;

        if ((kinds & MobHurtKind.Cold) != 0 && temperature && !Insulates(mob, -1f))
            return false;

        if ((kinds & MobHurtKind.Fire) != 0 && HasComp<FlammableComponent>(mob) && !bravesFire.Fire
            && !FireProof(mob))
            return false;

        return (kinds & MobHurtKind.ToxicAir) == 0
               || bravesFire.Smoke
               || !HasComp<RespiratorComponent>(mob)
               || HasComp<BreathingImmunityComponent>(mob)
               || _internals.AreInternalsWorking(mob);
    }

    /// <summary>Whether the mob's body and clothing keep out most heat flowing the way of <paramref name="sign"/>.</summary>
    private bool Insulates(EntityUid mob, float sign)
    {
        var ev = new ModifyChangedTemperatureEvent(sign);
        RaiseLocalEvent(mob, ev);
        return MathF.Abs(ev.TemperatureDelta) <= Insulated;
    }

    /// <summary>Whether the mob's clothing keeps off most of a fire's burns.</summary>
    private bool FireProof(EntityUid mob)
    {
        var ev = new GetFireProtectionEvent();
        RaiseLocalEvent(mob, ref ev);
        if (TryComp<InventoryComponent>(mob, out var inventory))
            _inventory.RelayEvent((mob, inventory), ref ev);
        return ev.Multiplier <= Insulated;
    }

    /// <summary>What the damage that hurt the mob on its tile was, by the hurt types it counts.</summary>
    private MobHurtKind Classify(EntityUid mob, MobHazardComponent comp, DamageSpecifier delta, EntityUid grid, Vector2i tile)
    {
        var kinds = MobHurtKind.None;
        foreach (var type in comp.HurtTypes)
        {
            if (!delta.DamageDict.TryGetValue(type, out var amount) || amount <= 0)
                continue;

            kinds |= type.Id switch
            {
                "Heat" => OnFire(grid, tile) ? MobHurtKind.Fire : MobHurtKind.Heat,
                "Cold" => MobHurtKind.Cold,
                "Blunt" when CompOrNull<BarotraumaComponent>(mob)?.TakingDamage == true => MobHurtKind.Pressure,
                "Poison" or "Asphyxiation" => MobHurtKind.ToxicAir,
                _ => MobHurtKind.Other,
            };
        }

        return kinds;
    }

    /// <summary>Whether an entity of the set is anchored on the tile.</summary>
    private bool HasHazardEntity(EntityUid grid, MapGridComponent gridComp, Vector2i tile, ProtoId<MobHazardSetPrototype> set)
    {
        var key = (grid, tile, set);
        if (_anchoredCache.TryGetValue(key, out var cached))
            return cached;

        var found = false;
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, gridComp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (!Matches(uid.Value, set))
                continue;

            found = true;
            break;
        }

        if (_anchoredCache.Count >= TileCap)
            _anchoredCache.Clear();

        _anchoredCache[key] = found;
        return found;
    }

    /// <summary>Whether the point would hurt the mob. Points off any grid are never hazards.</summary>
    public bool IsHazard(Entity<MobHazardComponent?> mob, EntityCoordinates coordinates)
    {
        if (_transform.GetGrid(coordinates) is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        return IsHazard(mob, grid, _map.CoordinatesToTile(grid, gridComp, coordinates));
    }

    /// <summary>Whether any node of the path would hurt the mob.</summary>
    public bool PathCrossesHazard(Entity<MobHazardComponent?> mob, PathResultEvent path)
    {
        if (!Resolve(mob, ref mob.Comp, false))
            return false;

        // Nodes run on one grid for long stretches, so its component is looked up once per stretch.
        EntityUid? lastGrid = null;
        MapGridComponent? gridComp = null;
        foreach (var node in path.Path)
        {
            if (_transform.GetGrid(node.Coordinates) is not { } grid)
                continue;

            if (grid != lastGrid)
            {
                lastGrid = grid;
                gridComp = CompOrNull<MapGridComponent>(grid);
            }

            if (gridComp != null
                && IsHazard((mob.Owner, mob.Comp), grid, gridComp, _map.CoordinatesToTile(grid, gridComp, node.Coordinates)))
                return true;
        }

        return false;
    }

    /// <summary>Whether any node of the path lies in the blast of a primed explosive the mob runs from.</summary>
    public bool PathInBlast(Entity<MobHazardComponent?> mob, PathResultEvent path)
    {
        if (!Resolve(mob, ref mob.Comp, false) || !mob.Comp.Explosives || _loose.Count == 0)
            return false;

        foreach (var node in path.Path)
        {
            if (node.Coordinates.EntityId is { Valid: true } grid
                && TryComp<MapGridComponent>(grid, out var gridComp)
                && InBlast(mob.Comp, grid, _map.CoordinatesToTile(grid, gridComp, node.Coordinates)))
                return true;
        }

        return false;
    }

    /// <summary>Whether the mob stands on a hazard or was hurt by its surroundings a moment ago.</summary>
    public bool InHazard(Entity<MobHazardComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false))
            return false;

        var now = _timing.CurTime;
        // Burns taken on the way don't count for a mob that braves fire or smoke; the ground it stands on still does.
        return now < mob.Comp.HurtUntil && BravesFire(mob) is { Fire: false, Smoke: false }
            || now >= mob.Comp.GroundIgnoreUntil && IsHazard(mob, Transform(mob).Coordinates);
    }

    /// <summary>
    /// Counts an escape that found no way out. Past <see cref="MobHazardComponent.EscapeFailLimit"/> of them in a row
    /// with no hurt in between, the mob's ground stops counting as a reason to escape for a while.
    /// </summary>
    public void EscapeFailed(Entity<MobHazardComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false))
            return;

        var now = _timing.CurTime;
        if (now < mob.Comp.HurtUntil || now - mob.Comp.EscapeFailedAt > mob.Comp.EscapeFailWindow)
            mob.Comp.EscapeFails = 0;

        mob.Comp.EscapeFailedAt = now;
        if (now < mob.Comp.HurtUntil || ++mob.Comp.EscapeFails < mob.Comp.EscapeFailLimit)
            return;

        mob.Comp.EscapeFails = 0;
        mob.Comp.GroundIgnoreUntil = now + mob.Comp.AreaIgnore;
        if (_ai.Tracing)
            _ai.TraceNote(mob, "hazard", $"no way out in {mob.Comp.EscapeFailLimit} tries and no hurt: stays put");
    }

    /// <summary>Whether the mob burns on a tile that is otherwise safe, so rolling puts it out.</summary>
    public bool ShouldResistFire(Entity<MobHazardComponent?> mob)
    {
        return Resolve(mob, ref mob.Comp, false)
            && TryComp<FlammableComponent>(mob, out var flammable)
            && flammable is { OnFire: true, Resisting: false }
            && (_timing.CurTime < mob.Comp.GroundIgnoreUntil || !IsHazard(mob, Transform(mob).Coordinates));
    }

    /// <summary>Stops, drops and rolls to put the mob out.</summary>
    public void ResistFire(EntityUid uid)
    {
        _flammable.Resist(uid);
    }

    /// <summary>
    /// The free tiles within the mob's escape range that would not hurt it, nearest first. Tiles closer than
    /// <paramref name="min"/> are left out, so the walk there is a real move. A mob hurt by something it cannot see
    /// also keeps its <see cref="MobHazardComponent.HurtClearance"/>.
    /// </summary>
    public IEnumerable<EntityCoordinates> SafeTiles(Entity<MobHazardComponent> mob, PathfindingSystem pathfinding,
        float min = 0f)
    {
        var xform = Transform(mob);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            yield break;

        var origin = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        if (_timing.CurTime < mob.Comp.HurtUntil && !OnHazardEntity(mob, grid, gridComp, origin))
            min = Math.Max(min, mob.Comp.HurtClearance);

        var minSquared = min * min;
        foreach (var tile in TilesOutward(origin, mob.Comp.EscapeRange))
        {
            var coordinates = _map.GridTileToLocal(grid, gridComp, tile);
            if ((coordinates.Position - xform.LocalPosition).LengthSquared() < minSquared)
                continue;

            if (pathfinding.GetPoly(coordinates) is not { Data.IsFreeSpace: true }
                || IsHazard((mob, mob.Comp), grid, tile))
                continue;

            yield return coordinates;
        }
    }

    /// <summary>The tiles round the origin ring by ring out to <paramref name="range"/>, the origin left out: nearest first.</summary>
    public static IEnumerable<Vector2i> TilesOutward(Vector2i origin, int range)
    {
        for (var ring = 1; ring <= range; ring++)
        {
            for (var x = -ring; x <= ring; x++)
            {
                for (var y = -ring; y <= ring; y++)
                {
                    if (Math.Abs(x) != ring && Math.Abs(y) != ring)
                        continue;

                    yield return origin + new Vector2i(x, y);
                }
            }
        }
    }

    /// <summary>Whether a hazard from the mob's set stands on the tile, not harm with no source in sight.</summary>
    private bool OnHazardEntity(Entity<MobHazardComponent> mob, EntityUid grid, MapGridComponent gridComp,
        Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, gridComp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (Matches(uid.Value, mob.Comp.Set))
                return true;
        }

        return false;
    }

    /// <summary>Remembers the mob's tile as a hazard when damage with no attacker hurt it there.</summary>
    public void RecordHurt(Entity<MobHazardComponent?> mob, DamageSpecifier delta)
    {
        if (!Resolve(mob, ref mob.Comp, false)
            || !HurtBySurroundings(mob.Comp, delta))
            return;

        var now = _timing.CurTime;
        if (now < mob.Comp.AreaHurtUntil)
            return;

        var xform = Transform(mob);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        var tile = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        // A burning mob's own fire moves with it and marks no tile, but the fire or heat of the room it stands in does.
        var roomHurts = HarmfulAir(mob, grid, tile);
        if (!roomHurts && TryComp<FlammableComponent>(mob, out var flammable) && flammable.OnFire)
            return;

        // Hurt on tile after tile follows the mob, so it is ignored for a while and its tiles are forgotten. Not when
        // the air where it stands hurts: then the whole room is the hazard.
        if (!roomHurts && FollowsMob(mob.Comp, grid, tile, now))
        {
            mob.Comp.AreaHurtUntil = now + mob.Comp.AreaIgnore;
            mob.Comp.HurtUntil = TimeSpan.Zero;
            if (_learned.TryGetValue(grid, out var marked))
            {
                foreach (var (hurtGrid, hurtTile, _) in mob.Comp.RecentHurt)
                {
                    if (hurtGrid == grid)
                        marked.Remove(hurtTile);
                }
            }

            mob.Comp.RecentHurt.Clear();
            _tileCache.Clear();
            return;
        }

        mob.Comp.HurtUntil = now + mob.Comp.HurtMemory;
        if (!_learned.TryGetValue(grid, out var tiles))
            _learned[grid] = tiles = new Dictionary<Vector2i, (TimeSpan Until, MobHurtKind Kinds)>();

        var kinds = Classify(mob, mob.Comp, delta, grid, tile);
        if (tiles.TryGetValue(tile, out var known) && now < known.Until)
            kinds |= known.Kinds;
        else if (!tiles.ContainsKey(tile) && tiles.Count >= LearnedCap)
            tiles.Remove(Oldest(tiles));

        tiles[tile] = (now + LearnedMemory, kinds);
        _tileCache.Clear();
    }

    /// <summary>
    /// Marks the tiles round a mob hit from off its grid as under fire, for a mob that learns it
    /// (<see cref="MobHazardComponent.LearnsGunfire"/>).
    /// </summary>
    public void RecordGunfire(Entity<MobHazardComponent?> mob)
    {
        if (!Resolve(mob, ref mob.Comp, false) || !mob.Comp.LearnsGunfire)
            return;

        var xform = Transform(mob);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        if (!_learned.TryGetValue(grid, out var tiles))
            _learned[grid] = tiles = new Dictionary<Vector2i, (TimeSpan Until, MobHurtKind Kinds)>();

        var now = _timing.CurTime;
        var until = now + mob.Comp.GunfireMemory;
        var origin = _map.CoordinatesToTile(grid, gridComp, xform.Coordinates);
        var radius = mob.Comp.GunfireRadius;
        var fresh = false;
        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                var tile = origin + new Vector2i(dx, dy);
                var kinds = MobHurtKind.Gunfire;
                if (tiles.TryGetValue(tile, out var known) && now < known.Until)
                {
                    kinds |= known.Kinds;
                    if (known.Until > until)
                        until = known.Until;
                }
                else
                {
                    fresh = true;
                    if (!tiles.ContainsKey(tile) && tiles.Count >= LearnedCap)
                        tiles.Remove(Oldest(tiles));
                }

                tiles[tile] = (until, kinds);
                until = now + mob.Comp.GunfireMemory;
            }
        }

        _gunfire[grid] = now;
        if (fresh)
            _tileCache.Clear();
    }

    /// <summary>Whether the tile was hit from off the grid lately, whoever asks.</summary>
    public bool UnderFire(EntityUid grid, Vector2i tile)
    {
        return _learned.TryGetValue(grid, out var tiles)
            && tiles.TryGetValue(tile, out var learned)
            && (learned.Kinds & MobHurtKind.Gunfire) != 0
            && _timing.CurTime < learned.Until;
    }

    /// <summary>Whether the point was hit from off its grid lately. Points off any grid never are.</summary>
    public bool UnderFire(EntityCoordinates coordinates)
    {
        return _transform.GetGrid(coordinates) is { } grid
            && TryComp<MapGridComponent>(grid, out var gridComp)
            && UnderFire(grid, _map.CoordinatesToTile(grid, gridComp, coordinates));
    }

    /// <summary>How long ago the grid last took a hit that marked tiles under fire, or null when it never did.</summary>
    public TimeSpan? SinceGunfire(EntityUid grid)
    {
        return _gunfire.TryGetValue(grid, out var at) ? _timing.CurTime - at : null;
    }

    /// <summary>Drops the cached tile answers once they are <see cref="TileMemory"/> old.</summary>
    private void FreshCache()
    {
        var now = _timing.CurTime;
        if (now < _cacheUntil)
            return;

        _cacheUntil = now + TileMemory;
        _tileCache.Clear();
        _anchoredCache.Clear();
    }

    /// <summary>The air on the mob's own tile, read once a tick.</summary>
    private GasMixture? OwnAir(EntityUid mob)
    {
        if (_timing.CurTick != _airTick)
        {
            _airTick = _timing.CurTick;
            _ownAir.Clear();
        }

        if (!_ownAir.TryGetValue(mob, out var air))
            _ownAir[mob] = air = _atmos.GetTileMixture((mob, null));

        return air;
    }

    /// <summary>Adds the tile to the mob's recent hurt and says whether enough tiles were hurt lately.</summary>
    private static bool FollowsMob(MobHazardComponent comp, EntityUid grid, Vector2i tile, TimeSpan now)
    {
        comp.RecentHurt.RemoveAll(hurt => now - hurt.At > comp.AreaWindow);
        if (!comp.RecentHurt.Exists(hurt => hurt.Grid == grid && hurt.Tile == tile))
            comp.RecentHurt.Add((grid, tile, now));

        return comp.RecentHurt.Count >= comp.AreaTiles;
    }

    private static bool HurtBySurroundings(MobHazardComponent comp, DamageSpecifier delta)
    {
        foreach (var type in comp.HurtTypes)
        {
            if (delta.DamageDict.TryGetValue(type, out var amount) && amount > 0)
                return true;
        }

        return false;
    }

    private static Vector2i Oldest(Dictionary<Vector2i, (TimeSpan Until, MobHurtKind Kinds)> tiles)
    {
        var oldest = default(Vector2i);
        var earliest = TimeSpan.MaxValue;
        foreach (var (tile, learned) in tiles)
        {
            if (learned.Until >= earliest)
                continue;

            earliest = learned.Until;
            oldest = tile;
        }

        return oldest;
    }

    /// <summary>
    /// Fire, or air whose temperature or pressure would hurt the mob. A mob that braves fire still minds a gas fire,
    /// and one that braves smoke minds neither a tile fire's heat nor its smoke, only bad pressure.
    /// </summary>
    private bool HarmfulAir(EntityUid mob, EntityUid grid, Vector2i tile, MobBravesFireEvent braves = default)
    {
        if (braves.Fire ? _atmos.IsHotspotActive(grid, tile) : OnFire(grid, tile) || NearFire(mob, grid, tile))
            return true;

        // With the map given, a tile the grid keeps no air for reads as the planet's air, not as vacuum.
        if (_atmos.GetTileMixture(grid, Transform(grid).MapUid, tile) is not { } air)
            return false;

        // As with pressure: a mob already burning or freezing flees bad air, and otherwise only a mob in tolerable
        // air avoids it, or on a frozen planet every tile would be a hazard.
        // A burning mob counts as one the heat hurts, even sealed in a suit that keeps its body cool.
        if (air.TotalMoles >= MinMoles
            && TryComp<TemperatureComponent>(mob, out var temperature)
            && HurtsAt(temperature, air.Temperature)
            && !(braves.Smoke && air.Temperature > Atmospherics.T20C)
            && (temperature.TakingDamage
                || TryComp<FlammableComponent>(mob, out var burning) && burning.OnFire
                || !(OwnAir(mob) is { TotalMoles: >= MinMoles } ownAir
                    && HurtsAt(temperature, ownAir.Temperature))))
            return true;

        // Air a breathing mob off internals can't breathe, low on oxygen or foul, is fled as bad pressure is: once it
        // is suffocating, or from breathable air, or every tile of a vented ship would be a hazard.
        // Judged by the gas this body breathes, so oxygen is foul to a vox.
        if (!braves.Smoke && TryComp<RespiratorComponent>(mob, out var respirator)
            && !_internals.AreInternalsWorking(mob))
        {
            var foul = CompOrNull<MobEvaComponent>(mob)?.FoulAir ?? DefaultFoulAir;
            var lungs = _eva.Breath(mob);
            if (!MobEvaSystem.IsBreathable(lungs, air, air.Pressure, foul)
                && (respirator.SuffocationCycles > 0
                    || OwnAir(mob) is { } breath && MobEvaSystem.IsBreathable(lungs, breath, breath.Pressure, foul)))
                return true;
        }

        // Pressure cannot hurt a mob sealed in a suit and helmet and breathing from a tank. But one with nothing to
        // do out in the vacuum of its own ship goes back inside, as a crewman would.
        if (_gear.IsSealed(mob))
            return air.Pressure < Atmospherics.WarningLowPressure && IdleOutsideShip(mob, grid, tile);
        if (!TryComp<BarotraumaComponent>(mob, out var barotrauma))
            return false;

        var pressure = air.Pressure;
        // Felt through the mob's suit: a suited mob already hurting is not driven off every vacuum tile.
        if (barotrauma.TakingDamage)
            return _barotrauma.GetFeltLowPressure(mob, barotrauma, pressure) <= Atmospherics.WarningLowPressure
                || _barotrauma.GetFeltHighPressure(mob, barotrauma, pressure) >= Atmospherics.WarningHighPressure;

        // Only a mob in good air avoids bad pressure, or on a vacuum rock every tile would be a hazard.
        return HurtsAt(mob, barotrauma, pressure)
            && OwnAir(mob) is { } own
            && !HurtsAt(mob, barotrauma, own.Pressure);
    }

    /// <summary>Idle crew avoid open space, but a vented deck still has posts and consoles to reach.</summary>
    private bool IdleOutsideShip(EntityUid mob, EntityUid grid, Vector2i tile)
    {
        return HasComp<ShuttleComponent>(grid)
            && TryComp<MapGridComponent>(grid, out var map)
            && (!_map.TryGetTileRef(grid, map, tile, out var turf) || turf.Tile.IsEmpty)
            && _doors.IsShipCrew(mob)
            && _doors.MemberGrid(mob) == grid
            && CompOrNull<MobSensesComponent>(mob)?.Hostile == null
            && !_jobs.TryGetActiveJob(mob, out _, out _);
    }

    /// <summary>
    /// Whether the tile burns: an atmos hotspot or an anchored tile fire.
    /// </summary>
    private bool OnFire(EntityUid grid, Vector2i tile)
    {
        if (_atmos.IsHotspotActive(grid, tile))
            return true;

        return TryComp<MapGridComponent>(grid, out var gridComp) && HasTileFire(grid, gridComp, tile);
    }

    /// <summary><see cref="OnFire(EntityUid, Vector2i)"/> with the grid's component already looked up.</summary>
    private bool OnFire(EntityUid grid, MapGridComponent? gridComp, Vector2i tile)
    {
        return _atmos.IsHotspotActive(grid, tile) || gridComp != null && HasTileFire(grid, gridComp, tile);
    }

    /// <summary>Whether a tile fire is anchored on the tile.</summary>
    private bool HasTileFire(EntityUid grid, MapGridComponent gridComp, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntitiesEnumerator(grid, gridComp, tile);
        while (anchored.MoveNext(out var ent))
        {
            if (HasComp<ESTileFireComponent>(ent))
                return true;
        }

        return false;
    }

    /// <summary>Whether a burning mob is within its <see cref="MobHazardComponent.FireClearance"/> of a fire.</summary>
    private bool NearFire(EntityUid mob, EntityUid grid, Vector2i tile)
    {
        var clearance = CompOrNull<MobHazardComponent>(mob)?.FireClearance ?? 0;
        if (clearance <= 0 || !TryComp<FlammableComponent>(mob, out var flammable) || !flammable.OnFire)
            return false;

        var gridComp = CompOrNull<MapGridComponent>(grid);
        for (var x = -clearance; x <= clearance; x++)
        {
            for (var y = -clearance; y <= clearance; y++)
            {
                if (OnFire(grid, gridComp, tile + new Vector2i(x, y)))
                    return true;
            }
        }

        return false;
    }

    private static bool HurtsAt(TemperatureComponent temperature, float air)
    {
        return air >= temperature.HeatDamageThreshold || air <= temperature.ColdDamageThreshold;
    }

    /// <summary>Whether the pressure hurts the mob, after its suit or other protection.</summary>
    private bool HurtsAt(EntityUid mob, BarotraumaComponent barotrauma, float pressure)
    {
        return _barotrauma.GetFeltLowPressure(mob, barotrauma, pressure) <= Atmospherics.HazardLowPressure
            || _barotrauma.GetFeltHighPressure(mob, barotrauma, pressure) >= Atmospherics.HazardHighPressure;
    }

    private bool Matches(EntityUid uid, ProtoId<MobHazardSetPrototype> set)
    {
        foreach (var registration in Registrations(set))
        {
            if (EntityManager.HasComponent(uid, registration.Type))
                return true;
        }

        if (!TryComp<TileEntityEffectComponent>(uid, out var tile) || !_proto.TryIndex(set, out var proto))
            return false;

        foreach (var effect in tile.Effects)
        {
            if (proto.TileEffects.Contains(effect.GetType().Name))
                return true;
        }

        return false;
    }

    /// <summary>The set's component registrations, thread-safe for the parallel pathfinder.</summary>
    private ComponentRegistration[] Registrations(ProtoId<MobHazardSetPrototype> set)
    {
        return _sets.GetOrAdd(set, ResolveSet);
    }

    private ComponentRegistration[] ResolveSet(ProtoId<MobHazardSetPrototype> set)
    {
        var found = new List<ComponentRegistration>();
        if (_proto.TryIndex(set, out var proto))
        {
            foreach (var name in proto.Components)
            {
                if (_factory.TryGetRegistration(name, out var registration))
                    found.Add(registration);
                else
                    Log.Error($"Hazard set {set} names unknown component {name}.");
            }
        }

        return found.ToArray();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _hazardPrototypes.Clear();
        if (args.WasModified<MobHazardSetPrototype>())
            _sets.Clear();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _learned.Clear();
        _gunfire.Clear();
        _tileCache.Clear();
        _anchoredCache.Clear();
        _ownAir.Clear();
        _cacheUntil = TimeSpan.Zero;
        _primed.Clear();
        _loose.Clear();
    }
}

/// <summary>What hurt a mob on a tile it learned, so a mob protected against it does not avoid the tile.</summary>
[Flags]
public enum MobHurtKind : byte
{
    None = 0,

    /// <summary>Too high or too low pressure.</summary>
    Pressure = 1 << 0,

    /// <summary>Hot air.</summary>
    Heat = 1 << 1,

    /// <summary>Cold air.</summary>
    Cold = 1 << 2,

    /// <summary>Air that poisons or suffocates.</summary>
    ToxicAir = 1 << 3,

    /// <summary>A fire on the tile.</summary>
    Fire = 1 << 4,

    /// <summary>Anything else, such as a shock, acid or radiation: avoided by every mob.</summary>
    Other = 1 << 5,

    /// <summary>Fire from off the grid, such as another ship's guns: avoided unless the mob braves it.</summary>
    Gunfire = 1 << 6,
}

/// <summary>Asks whether a mob stays on tiles under fire, such as a pilot who keeps the shuttle console while fit.</summary>
[ByRefEvent]
public record struct MobBravesGunfireEvent(bool Braves = false);

/// <summary>
/// Asks what of a tile fire a mob chances: crossing its burning tiles (Fire), or standing in its heat and smoke
/// (Smoke), such as a fire fighter on the way to an extinguisher or spraying at the fire's edge.
/// </summary>
[ByRefEvent]
public record struct MobBravesFireEvent(bool Fire = false, bool Smoke = false);

/// <summary>
/// Raised on a mob about to stop short of a hazard on its walk. Arrived ends the walk where it stands, as there is
/// nothing more to gain from going on, such as a fire fighter already in reach of the fire.
/// </summary>
[ByRefEvent]
public record struct MobHazardAheadEvent(bool Arrived = false);

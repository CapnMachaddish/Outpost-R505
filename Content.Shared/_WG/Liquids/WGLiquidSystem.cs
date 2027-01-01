using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameStates;
using Content.Shared._WG.GroundCover;
using Content.Shared.Buckle.Components;
using Content.Shared.Ghost;
using Content.Shared.Gravity;
using Content.Shared.Armor;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Physics.Events;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Liquids;

/// <summary>Loose objects with this component float on a liquid surface.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGBuoyantComponent : Component
{
    /// <summary>Optional bottle reservoir. Only closed containers with trapped air float.</summary>
    [DataField, AutoNetworkedField] public string? Reservoir;

    /// <summary>Only attached bags can be cut away by the server.</summary>
    public bool LiftBag;
}

/// <summary>Visible water column above a tile, in metres relative to the rim.</summary>
[Serializable, Robust.Shared.Serialization.NetSerializable]
public readonly record struct WGLiquidColumn(float Depth, float Surface, Color Tint, bool Infinite, bool Frozen = false,
    bool Compartment = false)
{
    /// <summary>A dry constructed floor still overrides the surrounding underwater map.</summary>
    public bool Stored => Depth > 0f || Compartment;

    /// <summary>Floodwater rises above deck level. Recessed pools stop at the rim.</summary>
    public bool Flood => !Infinite && Surface > 0f;

    /// <summary>Movement through an unbridged water column.</summary>
    public float Speed => Depth switch
    {
        <= 0f => 1f,
        < 0.35f => 0.8f,
        < WGSwimming.MinimumDepth => 0.5f,
        _ => 0.38f,
    };
}

/// <summary>Only finite or disturbed columns are stored on a grid.</summary>
[RegisterComponent]
public sealed partial class WGLiquidSurfaceComponent : Component
{
    /// <summary>Columns that differ from their terrain.</summary>
    public readonly Dictionary<Vector2i, WGLiquidColumn> Columns = new();
}

/// <summary>One local liquid column changed or was cleared.</summary>
[ByRefEvent]
public readonly record struct WGColumnChangedEvent(Vector2i Cell, WGLiquidColumn Column);

/// <summary>Loose objects may have lost their support on this tile.</summary>
[ByRefEvent]
public readonly record struct WGBridgeRemovedEvent(EntityCoordinates Position);

/// <summary>Raised on a mover when its immersion changes.</summary>
[ByRefEvent]
public readonly record struct WGLiquidContactEvent(WGLiquidColumn Column);

/// <summary>Reads actual terrain and local changes on the grid the traveller stands on.</summary>
public sealed partial class WGLiquidSystem : EntitySystem
{
    [Dependency] private OpenableSystem _caps = default!;
    [Dependency] private SharedSolutionContainerSystem _bottles = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    private readonly HashSet<Entity<InputMoverComponent>> _occupants = new();
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> Catwalk = "Catwalk";
    private readonly HashSet<EntityUid> _diving = new();
    private readonly Dictionary<EntityUid, WGLiquidColumn> _wet = new();
    private static readonly SoundSpecifier Stroke = new SoundPathSpecifier("/Audio/_WG/Liquids/stroke.ogg",
        AudioParams.Default.WithVolume(-9f));
    private static readonly SoundSpecifier Splash = new SoundCollectionSpecifier("FootstepWater");
    private readonly Dictionary<(EntityUid Grid, Vector2i Chunk), (Vector2i Low, Vector2i High)> _dirty = new();
    /// <summary>Spatial lookups since startup for the server performance sample.</summary>
    public long OccupantQueries { get; private set; }
    private HashSet<EntityUid> _changed = new();
    private HashSet<EntityUid> _processing = new();

    public override void Initialize()
    {
        base.Initialize();
        InitializePoolClimb();
        SubscribeLocalEvent<DidEquipEvent>(ev => GearChanged(ev.Equipee));
        SubscribeLocalEvent<DidUnequipEvent>(ev => GearChanged(ev.Equipee));
        SubscribeLocalEvent<TileChangedEvent>(OnTiles);
        SubscribeLocalEvent<TagComponent, AnchorStateChangedEvent>(OnBridgeChanged);
        SubscribeLocalEvent<WGSnowFootstepEvent>(OnFootstep);
        SubscribeLocalEvent<InputMoverComponent, PhysicsBodyStatusChangedEvent>(OnAir);
        SubscribeLocalEvent<InputMoverComponent, WeightlessnessChangedEvent>(OnGravity);
        SubscribeLocalEvent<InputMoverComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<InputMoverComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<InputMoverComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<InputMoverComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
    }

    /// <summary>Keep only changed columns and wake occupants of the changed cell.</summary>
    public void SetColumn(Entity<MapGridComponent> grid, Vector2i cell, WGLiquidColumn column)
    {
        var surface = EnsureComp<WGLiquidSurfaceComponent>(grid);
        var old = surface.Columns.GetValueOrDefault(cell);
        if (old == column)
            return;
        if (!column.Stored)
            surface.Columns.Remove(cell);
        else
            surface.Columns[cell] = column;
        if (old.Compartment != column.Compartment || old.Speed != column.Speed || old.Tint != column.Tint ||
            old.Infinite != column.Infinite || old.Flood != column.Flood || old.Frozen != column.Frozen ||
            (old.Depth >= 0.45f) != (column.Depth >= 0.45f) ||
            (old.Depth >= 0.9f) != (column.Depth >= 0.9f))
            RefreshTile(grid, cell);
        var ev = new WGColumnChangedEvent(cell, column);
        RaiseLocalEvent(grid.Owner, ref ev);
    }

    /// <summary>Whether the mover's last contact check found liquid.</summary>
    public bool IsWet(EntityUid uid) => _wet.ContainsKey(uid);

    /// <summary>Deep immersion for the client stroke animation, excluding waders and dry decks.</summary>
    public bool Swimming(EntityUid uid) => _diving.Contains(uid) ||
        _wet.TryGetValue(uid, out var column) && column.Depth >= WGSwimming.MinimumDepth;

    /// <summary>Whether a finite or disturbed column overrides the underlying terrain.</summary>
    public bool HasColumn(EntityUid grid, Vector2i cell) =>
        TryComp<WGLiquidSurfaceComponent>(grid, out var surface) && surface.Columns.ContainsKey(cell);

    /// <summary>Only exposed seabed has unlimited water. Constructed floors use the local flood level.</summary>
    public bool OpenSea(EntityUid grid, Vector2i cell) =>
        HasComp<WGSwimBelowComponent>(grid) && (!TryComp<WGLiquidSurfaceComponent>(grid, out var surface) ||
            !surface.Columns.TryGetValue(cell, out var column) || !column.Compartment);

    /// <summary>Whether a body is directly on the submerged terrain outside a compartment.</summary>
    public bool OpenSea(TransformComponent xf) => OpenSea(xf.ParentUid, xf.LocalPosition.Floored());

    /// <summary>Returns the current surface without allocating state for ordinary terrain.</summary>
    public WGLiquidColumn At(EntityUid grid, Vector2i index, Tile tile)
    {
        if (TryComp<WGLiquidSurfaceComponent>(grid, out var surface) &&
            surface.Columns.TryGetValue(index, out var changed))
            return changed;

        var def = _turf.GetContentTileDefinition(tile);
        return def.WGLiquidDepth > 0
            ? new WGLiquidColumn(def.WGLiquidDepth, 0, def.WGWaterColor, true)
            : default;
    }

    /// <summary>Depth above an exposed seabed position. Solid terrain, other grids and pools have no view.</summary>
    public float SeabedViewDepth(Entity<MapGridComponent> surface, Vector2i cell)
    {
        if (!_map.TryGetTile(surface.Comp, cell, out var tile) || tile.IsEmpty)
            return 0f;
        var def = _turf.GetContentTileDefinition(tile);
        return def.WGSeabedTile != null ? def.WGLiquidDepth : 0f;
    }

    /// <summary>Solid constructed floors cover their contents when viewed through the sea.</summary>
    public bool SubmergedRoof(Tile tile) =>
        !tile.IsEmpty && _turf.GetContentTileDefinition(tile) is
            { MapAtmosphere: false, Transparent: false, WGLiquidDepth: <= 0f, WGBedDepth: <= 0f, ID: not "WGIslandBase" };

    /// <summary>Check the same footprint for surface visibility and roof edges.</summary>
    public bool SubmergedRoof(MapGridComponent grid, Vector2i cell) =>
        _map.TryGetTile(grid, cell, out var tile) && SubmergedRoof(tile);

    /// <summary>Exposed straps reparent passengers without enclosing them.</summary>
    public bool Exposed(EntityUid uid, TransformComponent xform, EntityUid grid) =>
        xform.ParentUid == grid ||
        TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo == xform.ParentUid &&
        Transform(xform.ParentUid).ParentUid == grid;

    /// <summary>Accounts for bridges and airborne travellers before applying contact effects.</summary>
    public WGLiquidColumn Contact(EntityUid uid) => Contact(uid, out _);

    /// <summary>Return the tile used for the contact check so callers can also inspect its terrain.</summary>
    public WGLiquidColumn Contact(EntityUid uid, out TileRef tile)
    {
        tile = default;
        var xform = Transform(uid);
        if (Incorporeal(uid) || xform.GridUid is not { } grid || !Exposed(uid, xform, grid) ||
            !TryComp<MapGridComponent>(grid, out var mapGrid) ||
            !_map.TryGetTileRef(grid, mapGrid, xform.Coordinates, out tile))
            return default;

        var column = At(grid, tile.GridIndices, tile.Tile);
        if (column.Frozen || column.Depth <= 0 || Hovers(uid) || xform.ParentUid != grid && Hovers(xform.ParentUid) ||
            TryComp<PhysicsComponent>(uid, out var body) && body.BodyStatus == BodyStatus.InAir ||
            _gravity.IsWeightless(uid))
            return default;

        return Bridged(grid, mapGrid, tile.GridIndices) ? default : column;
    }

    /// <summary>Ghosts pass through water: it neither slows nor wets them, and they have no need to swim.</summary>
    public bool Incorporeal(EntityUid uid) => HasComp<GhostComponent>(uid);

    private bool Bridged(EntityUid grid, MapGridComponent mapGrid, Vector2i cell)
    {
        var anchored = _map.GetAnchoredEntities(grid, mapGrid, cell);
        while (anchored.MoveNext(out var other))
        {
            if (_tags.HasTag(other.Value, Catwalk))
                return true;
        }

        return false;
    }

    private void GearChanged(EntityUid uid)
    {
        if ((_wet.ContainsKey(uid) || _diving.Contains(uid)) && HasComp<MovementSpeedModifierComponent>(uid))
            _movement.RefreshMovementSpeedModifiers(uid);
    }

    /// <summary>Both ocean transfers and the visible waterline use the same flotation rule.</summary>
    public bool Floats(EntityUid uid)
    {
        if (Hovers(uid))
            return true;
        if (!TryComp<WGBuoyantComponent>(uid, out var item))
            return Supported(uid);
        return item.Reservoir is not { } name || _caps.IsClosed(uid) &&
            _bottles.TryGetSolution(uid, name, out _, out var mix) && mix.Volume < mix.MaxVolume * 0.5f;
    }

    /// <summary>Frontier hover vehicles keep their riders clear of the surface even while parked.</summary>
    public bool Hovers(EntityUid uid) => HasComp<CanMoveInAirComponent>(uid) && HasComp<VehicleComponent>(uid);

    /// <summary>A worn flotation vest or a strong swimmer supports the head even after incapacitation.</summary>
    public bool Supported(EntityUid uid) => CompOrNull<WGSwimTowComponent>(uid)?.HeldUp == true ||
        HasComp<InventoryComponent>(uid) && _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) &&
        CompOrNull<WGSwimGearComponent>(suit)?.Flotation == true;

    /// <summary>Combine natural swimming ability, the water's temperature, flippers, armoured outerwear and someone in tow.</summary>
    public (float Speed, float Effort) SwimmingModifiers(EntityUid uid)
    {
        var affinity = CompOrNull<WGSwimAffinityComponent>(uid);
        var thermal = CompOrNull<WGSwimThermalComponent>(uid);
        var tow = CompOrNull<WGSwimTowComponent>(uid);
        var speed = (affinity?.Speed ?? 1f) * (thermal?.CurrentSpeed ?? 1f) * (tow?.Speed ?? 1f);
        var effort = (affinity?.Effort ?? 1f) * (thermal?.CurrentEffort ?? 1f) * (tow?.Effort ?? 1f);
        if (!HasComp<InventoryComponent>(uid))
            return (speed, effort);
        var fins = _inventory.TryGetSlotEntity(uid, "shoes", out var shoes)
            ? CompOrNull<WGSwimGearComponent>(shoes) : null;
        var heavy = _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && HasComp<ArmorComponent>(suit);
        return (speed * (fins?.Speed ?? 1f), effort * (fins?.Effort ?? 1f) * (heavy ? 1.35f : 1f));
    }

    /// <summary>One breathing and rendering rule for swimmers, flooded decks and the lower map.</summary>
    public bool HeadUnder(EntityUid uid, WGLiquidColumn water)
    {
        if (Incorporeal(uid))
            return false;
        var xform = Transform(uid);
        if (xform.GridUid is { } grid && HasComp<WGSwimBelowComponent>(grid) && Exposed(uid, xform, grid) &&
            (!TryComp<MapGridComponent>(grid, out var map) || OpenSea(grid, _map.TileIndicesFor(grid, map, xform.Coordinates))))
            return true;
        if (water.Flood && water.Depth >= 0.9f)
            return true;
        if (water.Depth >= 0.45f && Supported(uid))
            return false;
        return water.Depth >= 0.45f && _mobs.IsIncapacitated(uid) ||
               water.Depth >= WGSwimming.MinimumDepth && TryComp<StaminaComponent>(uid, out var stamina) &&
               WGSwimming.Reserve(stamina) <= 0f;
    }

    /// <summary>A stationary mover can gain or lose support on any liquid grid.</summary>
    private void OnBridgeChanged(Entity<TagComponent> ent, ref AnchorStateChangedEvent args)
    {
        var xf = args.Transform;
        if (!_tags.HasTag(ent.Comp, Catwalk) || xf.GridUid is not { } grid ||
            !TryComp<MapGridComponent>(grid, out var map))
            return;

        RefreshTile((grid, map), _map.TileIndicesFor(grid, map, xf.Coordinates));
        if (!args.Anchored)
        {
            var removed = new WGBridgeRemovedEvent(xf.Coordinates);
            RaiseLocalEvent(grid, ref removed);
        }
    }

    private void OnTiles(ref TileChangedEvent args)
    {
        foreach (var cell in args.Changes)
        {
            if (cell.OldTile.IsEmpty || cell.NewTile.IsEmpty ||
                _turf.GetContentTileDefinition(cell.OldTile).WGLiquidDepth ==
                _turf.GetContentTileDefinition(cell.NewTile).WGLiquidDepth)
                continue;
            RefreshTile(args.Entity, cell.GridIndices);
        }
    }

    /// <summary>Queue movers standing where a basin, flood or ice sheet changed.</summary>
    public void RefreshTile(Entity<MapGridComponent> grid, Vector2i cell)
    {
        var key = (grid.Owner, WGSnowCover.ChunkOf(cell));
        if (!_dirty.TryGetValue(key, out var area))
            _dirty[key] = (cell, cell);
        else
            _dirty[key] = (new Vector2i(Math.Min(area.Low.X, cell.X), Math.Min(area.Low.Y, cell.Y)),
                new Vector2i(Math.Max(area.High.X, cell.X), Math.Max(area.High.Y, cell.Y)));
    }

    /// <summary>Client visuals can refresh loose objects in the same batched areas as movers.</summary>
    public event Action<EntityCoordinates, float>? SurfaceChanged;

    /// <summary>One lookup per changed chunk, with a tight radius for isolated edits.</summary>
    private void RefreshOccupants()
    {
        foreach (var ((uid, _), (low, high)) in _dirty)
        {
            if (!TryComp<MapGridComponent>(uid, out var grid) || TerminatingOrDeleted(uid))
                continue;
            var centre = low + (high - low) / 2;
            var radius = ((System.Numerics.Vector2) (high - centre)).Length() + 0.8f;
            _occupants.Clear();
            var at = _map.GridTileToLocal(uid, grid, centre);
            SurfaceChanged?.Invoke(at, radius * grid.TileSize);
            _lookup.GetEntitiesInRange(at, radius * grid.TileSize, _occupants, LookupFlags.Dynamic);
            OccupantQueries++;
            foreach (var ent in _occupants)
            {
                var xf = Transform(ent);
                if (xf.GridUid != uid)
                    continue;
                var cell = _map.TileIndicesFor(uid, grid, xf.Coordinates);
                if (cell.X >= low.X && cell.Y >= low.Y && cell.X <= high.X && cell.Y <= high.Y)
                    _changed.Add(ent.Owner);
            }
        }
        _dirty.Clear();
    }

    private void OnAir(Entity<InputMoverComponent> ent, ref PhysicsBodyStatusChangedEvent args)
    {
        _changed.Add(ent);
    }

    private void OnGravity(Entity<InputMoverComponent> ent, ref WeightlessnessChangedEvent args)
    {
        _changed.Add(ent);
    }

    private void OnFootstep(ref WGSnowFootstepEvent args)
    {
        if (args.Sound == null && _wet.TryGetValue(args.User, out var water))
            args.Sound = water.Depth >= WGSwimming.MinimumDepth ? Stroke : Splash;
    }

    private void OnMove(Entity<InputMoverComponent> ent, ref MoveEvent args)
    {
        if (args.OldPosition.EntityId != args.NewPosition.EntityId ||
            args.OldPosition.Position.Floored() != args.NewPosition.Position.Floored())
            _changed.Add(ent);
    }

    private void OnMapInit(Entity<InputMoverComponent> ent, ref MapInitEvent args)
    {
        _changed.Add(ent);
    }

    private void OnShutdown(Entity<InputMoverComponent> ent, ref ComponentShutdown args)
    {
        _changed.Remove(ent);
        _wet.Remove(ent);
        _diving.Remove(ent);
    }

    /// <summary>Refresh stationary occupants when the surface under them changes.</summary>
    public void Refresh(EntityUid uid)
    {
        if (HasComp<InputMoverComponent>(uid))
            _changed.Add(uid);
    }

    private void OnSpeed(Entity<InputMoverComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (_diving.Contains(ent))
        {
            var underwater = Math.Min(1f, 0.58f * SwimmingModifiers(ent).Speed);
            args.ModifySpeed(underwater, underwater);
            return;
        }
        if (!_wet.TryGetValue(ent, out var column))
            return;

        var cap = new GetSpeedModifierContactCapEvent();
        RaiseLocalEvent(ent, ref cap);
        var speed = column.Speed;
        if (column.Depth >= WGSwimming.MinimumDepth)
            speed = Math.Min(1f, speed * SwimmingModifiers(ent).Speed);
        args.ModifySpeed(MathF.Max(speed, cap.MaxWalkSlowdown), MathF.Max(speed, cap.MaxSprintSlowdown));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_dirty.Count > 0)
            RefreshOccupants();
        if (_changed.Count == 0)
            return;

        (_processing, _changed) = (_changed, _processing);
        foreach (var uid in _processing)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<InputMoverComponent>(uid))
                continue;

            var column = Contact(uid);
            var diving = OpenSea(Transform(uid)) && HasComp<StaminaComponent>(uid) && !Incorporeal(uid);
            var layerChanged = diving ? _diving.Add(uid) : _diving.Remove(uid);
            var previous = _wet.GetValueOrDefault(uid);
            // Equal-looking reservoirs can have different touch reactions.
            if (!layerChanged && previous == column && (column.Depth <= 0 || column.Infinite &&
                Transform(uid).GridUid is { } grid && !HasColumn(grid, Transform(uid).LocalPosition.Floored())))
                continue;
            if (column.Depth > 0)
                _wet[uid] = column;
            else
                _wet.Remove(uid);

            if ((layerChanged || previous.Speed != column.Speed) && HasComp<MovementSpeedModifierComponent>(uid))
                _movement.RefreshMovementSpeedModifiers(uid);
            var ev = new WGLiquidContactEvent(column);
            RaiseLocalEvent(uid, ref ev);
        }
        _processing.Clear();
    }
}

using System.Numerics;

using Content.Shared._WG.Caverns;
using Content.Shared._WG.RMCCore.Armor;
using Content.Shared._WG.Barricades;
using Content.Shared._RMC14.CCVar;

using Content.Shared._WG.RMCCore.Map;

using Content.Shared._WG.Xenonids.Announce;
using Content.Shared._WG.Xenonids.Construction;
using Content.Shared._WG.Xenonids.Construction.FloorResin;
using Content.Shared._WG.Xenonids.Construction.ResinHole;
using Content.Shared._WG.Xenonids.Construction.Tunnel;
using Content.Shared._WG.Xenonids.Egg;
using Content.Shared._WG.Xenonids.Hive;
using Content.Shared._WG.Xenonids.ManageHive.Boons;
using Content.Shared._WG.Xenonids.Rest;
using Content.Shared._WG.Xenonids.Designer;
using Content.Shared.Armor;
using Content.Shared.Climbing.Components;
using Content.Shared.Coordinates;
using Content.Shared.Tag;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Maps;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Xenonids.Weeds;

public abstract partial class SharedXenoWeedsSystem : EntitySystem
{

    [Dependency] private EntityLookupSystem _weedLookup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDirectionalAttackBlockSystem _directionBlocker = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private SharedGameTicker _gameTicker = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private InventorySystem _inventory = default!;

    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private RMCMapSystem _rmcMap = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedWGCavernStairsSystem _stairs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private ITileDefinitionManager _tile = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityManager _entities = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private WeedboundWallSystem _weedboundWall = default!;
    [Dependency] private DesignerNodeBindingSystem _designerBinding = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> PlatformTag = "Platform";

    private readonly HashSet<EntityUid> _toUpdate = new();
    private readonly HashSet<EntityUid> _intersecting = new();

    private EntityQuery<AffectableByWeedsComponent> _affectedQuery;
    private EntityQuery<XenoWeedsComponent> _weedsQuery;
    private EntityQuery<WGXenoWildWeedsComponent> _wildWeedsQuery;
    private EntityQuery<ResinSlowdownModifierComponent> _slowResinQuery;
    private EntityQuery<ResinSpeedupModifierComponent> _fastResinQuery;
    private EntityQuery<XenoComponent> _xenoQuery;
    private EntityQuery<BlockWeedsComponent> _blockWeedsQuery;
    private EntityQuery<HiveMemberComponent> _hiveMemberQuery;


    public override void Initialize()
    {
        _affectedQuery = GetEntityQuery<AffectableByWeedsComponent>();
        _weedsQuery = GetEntityQuery<XenoWeedsComponent>();
        _wildWeedsQuery = GetEntityQuery<WGXenoWildWeedsComponent>();
        _slowResinQuery = GetEntityQuery<ResinSlowdownModifierComponent>();
        _fastResinQuery = GetEntityQuery<ResinSpeedupModifierComponent>();
        _xenoQuery = GetEntityQuery<XenoComponent>();
        _blockWeedsQuery = GetEntityQuery<BlockWeedsComponent>();
        _hiveMemberQuery = GetEntityQuery<HiveMemberComponent>();

        SubscribeLocalEvent<XenoWeedsComponent, AnchorStateChangedEvent>(OnWeedsAnchorChanged);
        SubscribeLocalEvent<XenoWeedsComponent, ComponentShutdown>(OnModifierShutdown);
        SubscribeLocalEvent<XenoWeedsComponent, ComponentRemove>(OnWeedsRemove);
        SubscribeLocalEvent<XenoWeedsComponent, EntityTerminatingEvent>(OnWeedsTerminating);
        SubscribeLocalEvent<XenoWeedsComponent, MapInitEvent>(OnWeedsMapInit);
        SubscribeLocalEvent<XenoWeedsComponent, StartCollideEvent>(OnWeedsStartCollide);
        SubscribeLocalEvent<XenoWeedsComponent, EndCollideEvent>(OnWeedsEndCollide);
        SubscribeLocalEvent<XenoWeedsComponent, ExaminedEvent>(OnWeedsExamined);

        SubscribeLocalEvent<XenoWallWeedsComponent, ComponentRemove>(OnWallWeedsRemove);
        SubscribeLocalEvent<XenoWallWeedsComponent, EntityTerminatingEvent>(OnWallWeedsRemove);

        SubscribeLocalEvent<XenoWeedableComponent, AnchorStateChangedEvent>(OnWeedableAnchorStateChanged);
        SubscribeLocalEvent<XenoWeedableComponent, ComponentRemove>(OnWeedableRemove);
        SubscribeLocalEvent<XenoWeedableComponent, EntityTerminatingEvent>(OnWeedableRemove);

        SubscribeLocalEvent<DamageOffWeedsComponent, MapInitEvent>(OnDamageOffWeedsMapInit);

        SubscribeLocalEvent<AffectableByWeedsComponent, RefreshMovementSpeedModifiersEvent>(WeedsRefreshPassiveSpeed);
        SubscribeLocalEvent<AffectableByWeedsComponent, XenoOvipositorChangedEvent>(WeedsOvipositorChanged);
        SubscribeLocalEvent<AffectableByWeedsComponent, HiveChangedEvent>(OnAffectedHiveChanged);
        SubscribeLocalEvent<AffectableByWeedsComponent, DidEquipEvent>(OnEquip);
        SubscribeLocalEvent<AffectableByWeedsComponent, DidUnequipEvent>(OnUnequip);
        SubscribeLocalEvent<XenoWeedsComponent, HiveChangedEvent>(OnWeedsHiveChanged);

        SubscribeLocalEvent<XenoWeedsSpreadingComponent, MapInitEvent>(OnSpreadingMapInit);

        SubscribeLocalEvent<ResinSlowdownModifierComponent, ComponentShutdown>(OnModifierShutdown);
        SubscribeLocalEvent<ResinSlowdownModifierComponent, StartCollideEvent>(OnResinSlowdownStartCollide);
        SubscribeLocalEvent<ResinSlowdownModifierComponent, EndCollideEvent>(OnResinSlowdownEndCollide);

        SubscribeLocalEvent<ResinSpeedupModifierComponent, ComponentShutdown>(OnModifierShutdown);
        SubscribeLocalEvent<ResinSpeedupModifierComponent, StartCollideEvent>(OnResinSpeedupStartCollide);
        SubscribeLocalEvent<ResinSpeedupModifierComponent, EndCollideEvent>(OnResinSpeedupEndCollide);

        UpdatesAfter.Add(typeof(SharedPhysicsSystem));
    }

    private void OnWeedsExamined(Entity<XenoWeedsComponent> weeds, ref ExaminedEvent args)
    {
        if (!HasComp<XenoComponent>(args.Examiner))
            return;

        if (weeds.Comp.FruitGrowthMultiplier == 1.0f)
            return;

        using (args.PushGroup(nameof(XenoWeedsComponent)))
        {
            args.PushMarkup(Loc.GetString("rmc-xeno-fruit-weed-boost", ("percent", (int)(weeds.Comp.FruitGrowthMultiplier * 100))));
        }
    }

    private void OnWeedsAnchorChanged(Entity<XenoWeedsComponent> weeds, ref AnchorStateChangedEvent args)
    {
        // A grid split moves the weeds with an unanchor and an anchor.
        if (_net.IsServer && !args.Anchored && !EntityManager.System<Content.Shared._WG.EngineCompat.SharedWGReanchorSystem>().IsReanchoring(weeds))
            QueueDel(weeds);
    }

    private void OnModifierShutdown<T>(Entity<T> ent, ref ComponentShutdown args) where T : IComponent
    {
        if (!TryComp(ent, out PhysicsComponent? phys))
            return;

        _toUpdate.UnionWith(_physics.GetContactingEntities(ent, phys));
    }

    private int _largestWeedRange;

    /// <summary>Spread and adoption use the same square of grid tiles around a node.</summary>
    protected static bool InWeedRange(Vector2i tile, Vector2i source, int range)
    {
        var offset = Vector2.Abs(tile - source);
        return offset.X < range && offset.Y < range;
    }

    private void OnWeedsTerminating(Entity<XenoWeedsComponent> ent, ref EntityTerminatingEvent args)
    {
        _designerBinding.CleanupWeeds(ent.Owner);
        _weedboundWall.HandleWeedsTerminating(ent.Owner, ent.Comp);

        if (!ent.Comp.IsSource)
        {
            if (_weedsQuery.TryComp(ent.Comp.Source, out var weeds))
            {
                weeds.Spread.Remove(ent);
                Dirty(ent.Comp.Source.Value, weeds);
            }

            foreach (var weededEntity in ent.Comp.LocalWeeded)
            {
                // WOLFGATE: communications towers are cut
                _appearance.SetData(weededEntity, WeededEntityLayers.Layer, false);
            }

            return;
        }

        // During recursive deletion the grid's spatial index can be gone before its weed nodes.
        var xform = Transform(ent);
        if (TerminatingOrDeleted(xform.MapUid) || xform.GridUid is { } parent && TerminatingOrDeleted(parent))
            return;

        // Find alternatives once per dying node. Natural patches and wild cores have no player hive.
        var alternatives = new List<(Entity<XenoWeedsComponent> Node, Vector2i Tile)>();
        var grid = xform.GridUid.GetValueOrDefault();
        MapGridComponent? gridComp = null;
        if (_net.IsServer && ent.Comp.Spread.Count > 0 && ent.Comp.Level > 0 &&
            TryComp(xform.GridUid, out gridComp) && _hive.HasHive(ent.Owner))
        {
            // Two square footprints can overlap at their far corners, even for unequal ranges.
            var radius = 2 * MathF.Sqrt(2) * _largestWeedRange * gridComp.TileSize;
            var position = _transform.GetMapCoordinates(ent);
            foreach (var node in _weedLookup.GetEntitiesInRange<XenoWeedsComponent>(position, radius))
            {
                if (node.Owner != ent.Owner && node.Comp.IsSource && node.Comp.Level == ent.Comp.Level &&
                    !TerminatingOrDeleted(node.Owner) && !EntityManager.IsQueuedForDeletion(node.Owner) &&
                    Transform(node.Owner).GridUid == grid && _hive.FromSameHive(ent.Owner, node.Owner))
                    alternatives.Add((node, _mapSystem.CoordinatesToTile(grid, gridComp, Transform(node).Coordinates)));
            }
        }

        foreach (var spread in ent.Comp.Spread)
        {
            if (TerminatingOrDeleted(spread))
                continue;

            if (_weedsQuery.TryComp(spread, out var weeds))
            {
                var adopted = false;
                if (alternatives.Count > 0 && gridComp != null && Transform(spread).GridUid == grid)
                {
                    var tile = _mapSystem.CoordinatesToTile(grid, gridComp, Transform(spread).Coordinates);
                    foreach (var (node, source) in alternatives)
                    {
                        if (!InWeedRange(tile, source, node.Comp.Range))
                            continue;

                        AssignSource((spread, weeds), (node.Owner, node.Comp));
                        adopted = true;
                        break;
                    }
                }

                if (adopted)
                    continue;
                weeds.Source = null;
                Dirty(spread, weeds);
            }

            var timed = EnsureComp<TimedDespawnComponent>(spread);
            var offset = _random.Next(ent.Comp.MinRandomDelete, ent.Comp.MaxRandomDelete);
            timed.Lifetime = (float)offset.TotalSeconds;
        }

        ent.Comp.Spread.Clear();
        Dirty(ent);
    }

    private void OnWeedsRemove(Entity<XenoWeedsComponent> ent, ref ComponentRemove args)
    {
        // ComponentRemove can happen without the entity being deleted (e.g. prototype swaps / admin actions).
        // Only clear associations in that case; entity deletion should be handled by EntityTerminating to
        // ensure weedbound structures collapse correctly.
        if (TerminatingOrDeleted(ent.Owner))
            return;

        _designerBinding.CleanupWeeds(ent.Owner);
        _weedboundWall.HandleWeedsShutdown(ent.Owner, ent.Comp);
    }

    private void OnWeedsMapInit(Entity<XenoWeedsComponent> ent, ref MapInitEvent args)
    {
        _largestWeedRange = Math.Max(_largestWeedRange, ent.Comp.Range);

        // Weedbound structures register themselves on their own MapInit/Startup.
        // Only do the expensive rebuild pass if we have serialized runtime bookkeeping to clear.
        if (ent.Comp.WeedboundStructures.Count > 0)
            _weedboundWall.RebuildWeedboundForWeeds(ent.Owner);

        foreach (var intersecting in _physics.GetEntitiesIntersectingBody(ent, (int)CollisionGroup.MobLayer))
        {
            if (_affectedQuery.HasComp(intersecting))
                _toUpdate.Add(intersecting);
        }
    }

    private void OnWeedsStartCollide(Entity<XenoWeedsComponent> ent, ref StartCollideEvent args)
    {
        var other = args.OtherEntity;
        // Adjacent weed types can have different healing and movement modifiers.
        if (_affectedQuery.HasComp(other))
            _toUpdate.Add(other);
    }

    private void OnWeedsEndCollide(Entity<XenoWeedsComponent> ent, ref EndCollideEvent args)
    {
        var other = args.OtherEntity;
        if (_affectedQuery.TryComp(other, out var affected) && affected.OnXenoWeeds)
            _toUpdate.Add(other);
    }

    private void OnWallWeedsRemove<T>(Entity<XenoWallWeedsComponent> ent, ref T args)
    {
        if (!TryComp(ent.Comp.Weeds, out XenoWeedsComponent? weeds))
            return;

        weeds.Spread.Remove(ent);
        Dirty(ent.Comp.Weeds.Value, weeds);
    }

    private void OnWeedableAnchorStateChanged(Entity<XenoWeedableComponent> weedable, ref AnchorStateChangedEvent args)
    {
        if (_net.IsServer && !args.Anchored && !EntityManager.System<Content.Shared._WG.EngineCompat.SharedWGReanchorSystem>().IsReanchoring(weedable))
            QueueDel(weedable.Comp.Entity);
    }

    private void OnWeedableRemove<T>(Entity<XenoWeedableComponent> weedable, ref T args)
    {
        if (_net.IsServer && weedable.Comp.Entity != null)
        {
            QueueDel(weedable.Comp.Entity);
        }
    }

    private void OnDamageOffWeedsMapInit(Entity<DamageOffWeedsComponent> damage, ref MapInitEvent args)
    {
        damage.Comp.DamageAt = _timing.CurTime + damage.Comp.Every;
    }

    // Friend or foe depends on hive membership, which is set after spawn, so the speed has to be recomputed.
    private void OnAffectedHiveChanged(Entity<AffectableByWeedsComponent> ent, ref HiveChangedEvent args)
    {
        _toUpdate.Add(ent);
    }

    private void OnWeedsHiveChanged(Entity<XenoWeedsComponent> ent, ref HiveChangedEvent args)
    {
        if (TryComp(ent, out PhysicsComponent? phys))
            _toUpdate.UnionWith(_physics.GetContactingEntities(ent, phys));
    }

    private void OnEquip(Entity<AffectableByWeedsComponent> ent, ref DidEquipEvent args)
    {
        if (ent.Comp.OnXenoWeeds || ent.Comp.OnXenoSlowResin)
            _toUpdate.Add(ent);
    }

    private void OnUnequip(Entity<AffectableByWeedsComponent> ent, ref DidUnequipEvent args)
    {
        if (ent.Comp.OnXenoWeeds || ent.Comp.OnXenoSlowResin)
            _toUpdate.Add(ent);
    }

    /// <summary>The RMC tier marker can outlive the armor that granted it.</summary>
    private bool HasWeedProtection(EntityUid wearer)
    {
        return TryComp<RMCArmorSpeedTierUserComponent>(wearer, out var tier) && !string.IsNullOrEmpty(tier.SpeedTier) ||
               _inventory.TryGetSlotEntity(wearer, "outerClothing", out var suit) && HasComp<ArmorComponent>(suit);
    }

    private void WeedsRefreshPassiveSpeed(Entity<AffectableByWeedsComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!TryComp<PhysicsComponent>(ent, out var physicsComponent))
            return;

        var speedWeeds = 0.0f;
        var speedResin = 0.0f;
        var isXeno = _xenoQuery.HasComp(ent);
        //Checks hive for applying slows now
        //Weed speedup only effects xenos, but slowdown does not hurt hive mems
        //Fast resin speedup only effect xenos, but sticky also doesn't hurt hive mems
        _hiveMemberQuery.TryComp(ent, out var hive);

        var anyWeeds = false;
        var anySlowResin = false;
        var anyFastResin = false;
        var friendlyWeeds = false;
        var healing = 0f;
        bool? protectedByArmor = null;
        var entriesResin = 0;
        var entriesWeeds = 0;

        _intersecting.Clear();
        _physics.GetContactingEntities((ent, physicsComponent), _intersecting);

        if (TryComp(ent, out TransformComponent? transform) &&
            transform.Anchored)
        {
            var anchoredQuery = _rmcMap.GetAnchoredEntitiesEnumerator(ent);
            while (anchoredQuery.MoveNext(out var anchored))
            {
                _intersecting.Add(anchored);
            }
        }

        foreach (var contacting in _intersecting)
        {
            if (_slowResinQuery.TryComp(contacting, out var slowResin))
            {
                if (hive == null || !_hive.IsMember(contacting, hive.Hive))
                {
                    if (protectedByArmor ??= HasWeedProtection(ent.Owner))
                        speedResin += slowResin.OutsiderSpeedModifierArmor;
                    else
                        speedResin += slowResin.OutsiderSpeedModifier;

                    entriesResin++;
                }
                anySlowResin = true;
                continue;
            }

            if (_fastResinQuery.TryComp(contacting, out var fastResin))
            {
                if (isXeno && hive != null && _hive.IsMember(contacting, hive.Hive))
                {
                    speedResin += fastResin.HiveSpeedModifier;
                    entriesResin++;
                }
                anyFastResin = true;
                continue;
            }

            if (!_weedsQuery.TryComp(contacting, out var weeds))
                continue;

            anyWeeds = true;

            // Aerumna's wild weeds nurture every xeno as its own hive's would
            if (isXeno && (hive != null && _hive.IsMember(contacting, hive.Hive) || _wildWeedsQuery.HasComp(contacting)))
            {
                speedWeeds += weeds.SpeedMultiplierXeno;
                healing = MathF.Max(healing, weeds.HealingMultiplier);
                friendlyWeeds = true;
                entriesWeeds++;
            }
            // Weeds never slow a xeno that has no hive or sits on weeds nobody owns; only a rival hive's weeds do
            else if (isXeno && (!_hive.HasHive(ent.Owner) || !_hive.HasHive(contacting)))
            {
                speedWeeds += 1f;
                entriesWeeds++;
            }
            else if (hive == null || !_hive.IsMember(contacting, hive.Hive))
            {
                if (protectedByArmor ??= HasWeedProtection(ent.Owner))
                    speedWeeds += weeds.SpeedMultiplierOutsiderArmor;
                else
                    speedWeeds += weeds.SpeedMultiplierOutsider;

                entriesWeeds++;
            }
        }

        if (!anyWeeds &&
            Transform(ent).Anchored &&
            _rmcMap.HasAnchoredEntityEnumerator<XenoWeedsComponent>(ent.Owner.ToCoordinates()))
        {
            anyWeeds = true;
        }
        //Resin + Weed Speedups stack, but resin + weed slowdowns do not
        var finalSpeed = 1.0f;
        if (entriesWeeds > 0)
            speedWeeds /= entriesWeeds;

        if (entriesResin > 0)
            speedResin /= entriesResin;

        //If Weeds is a speedup, let them stack, otherwise treat them as slowdownss
        if ((speedWeeds > 1 || speedResin > 1) && entriesResin > 0 && entriesWeeds > 0)
            finalSpeed = speedWeeds * speedResin;
        else if (entriesResin > 0)
            finalSpeed = speedResin;
        else if (entriesWeeds > 0)
            finalSpeed = speedWeeds;

        args.ModifySpeed(finalSpeed, finalSpeed);

        ent.Comp.OnXenoWeeds = anyWeeds;
        ent.Comp.OnFriendlyWeeds = friendlyWeeds;
        ent.Comp.WeedHealingMultiplier = friendlyWeeds ? healing : 1f;
        ent.Comp.OnXenoSlowResin = anySlowResin;
        ent.Comp.OnXenoFastResin = anyFastResin;
        Dirty(ent);
    }

    private void WeedsOvipositorChanged(Entity<AffectableByWeedsComponent> ent, ref XenoOvipositorChangedEvent args)
    {
        if (_affectedQuery.TryComp(ent, out var affected) && !affected.OnXenoSlowResin)
            _toUpdate.Add(ent);
    }

    public bool HasWeedsNearby(Entity<MapGridComponent> grid, EntityCoordinates coordinates, int range = 5)
    {
        var position = _mapSystem.LocalToTile(grid, grid, coordinates);
        var checkArea = new Box2(position.X - range + 1, position.Y - range + 1, position.X + range, position.Y + range);
        var enumerable = _mapSystem.GetLocalAnchoredEntities(grid, grid, checkArea);

        foreach (var anchored in enumerable)
        {
            if (TryComp<XenoWeedsComponent>(anchored, out var weeds) && weeds.IsSource)
                return true;
        }

        return false;
    }

    public bool IsOnHiveWeeds(Entity<MapGridComponent> grid, EntityCoordinates coordinates, bool sourceOnly = false)
    {
        var weed = GetWeedsOnFloor(grid, coordinates, sourceOnly);
        if (!TryComp(weed, out XenoWeedsComponent? weedComp))
        {
            return false;
        }

        // Some structures produce hive weed and act like a hive weed source, but they themselves are not hiveweeds.
        // For the purposes of this function, those structures are hive weed sources.
        return _prototype.TryIndex(weedComp.Spawns, out var spawns) &&
               spawns.HasComponent<HiveWeedsComponent>();
    }

    public bool IsOnWeeds(Entity<MapGridComponent> grid, EntityCoordinates coordinates, bool sourceOnly = false)
    {
        return GetWeedsOnFloor(grid, coordinates, sourceOnly) != null;
    }

    public Entity<XenoWeedsComponent>? GetWeedsOnFloor(Entity<MapGridComponent> grid, EntityCoordinates coordinates, bool sourceOnly = false)
    {
        var position = _mapSystem.LocalToTile(grid, grid, coordinates);
        var enumerator = _mapSystem.GetAnchoredEntities(grid, grid, position);

        while (enumerator.MoveNext(out var anchored))
        {
            if (!_weedsQuery.TryComp(anchored, out var weeds))
                continue;

            if (!sourceOnly || weeds.IsSource)
                return (anchored.Value, weeds);
        }

        return null;
    }

    public EntityUid? GetWeedsOnFloor(EntityCoordinates coordinates, bool sourceOnly = false)
    {
        if (_transform.GetGrid(coordinates) is not { } gridId ||
            !TryComp(gridId, out MapGridComponent? grid))
            return null;

        return GetWeedsOnFloor((gridId, grid), coordinates, sourceOnly);
    }

    public bool IsOnWeeds(Entity<TransformComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp))
            return false;

        var coordinates = _rmcMap.SnapToGrid(_transform.GetMoverCoordinates(entity, entity.Comp));

        if (_transform.GetGrid(coordinates) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? grid))
        {
            return false;
        }

        return IsOnWeeds((gridUid, grid), coordinates);
    }

    public bool IsOnFriendlyWeeds(Entity<TransformComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp))
            return false;

        var coordinates = _rmcMap.SnapToGrid(_transform.GetMoverCoordinates(entity, entity.Comp));
        if (_transform.GetGrid(coordinates) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? grid))
        {
            return false;
        }

        var weeds = GetWeedsOnFloor((gridUid, grid), coordinates);
        if (weeds == null)
            return false;

        if (_wildWeedsQuery.HasComp(weeds.Value) && HasComp<XenoComponent>(entity))
            return true;

        if (!_hive.FromSameHive(entity.Owner, weeds.Value.Owner))
            return false;

        return true;
    }

    private void OnResinSlowdownStartCollide(Entity<ResinSlowdownModifierComponent> ent, ref StartCollideEvent args)
    {
        var other = args.OtherEntity;
        if (_affectedQuery.TryComp(other, out var affected) && !affected.OnXenoSlowResin)
            _toUpdate.Add(other);
    }

    private void OnResinSlowdownEndCollide(Entity<ResinSlowdownModifierComponent> ent, ref EndCollideEvent args)
    {
        var other = args.OtherEntity;
        if (_affectedQuery.TryComp(other, out var affected) && affected.OnXenoSlowResin)
            _toUpdate.Add(other);
    }

    private void OnResinSpeedupStartCollide(Entity<ResinSpeedupModifierComponent> ent, ref StartCollideEvent args)
    {
        var other = args.OtherEntity;
        if (_affectedQuery.TryComp(other, out var affected) && !affected.OnXenoFastResin)
            _toUpdate.Add(other);
    }

    private void OnResinSpeedupEndCollide(Entity<ResinSpeedupModifierComponent> ent, ref EndCollideEvent args)
    {
        var other = args.OtherEntity;
        if (_affectedQuery.TryComp(other, out var affected) && affected.OnXenoFastResin)
            _toUpdate.Add(other);
    }

    private void OnSpreadingMapInit(Entity<XenoWeedsSpreadingComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.SpreadAt = _timing.CurTime + ent.Comp.SpreadDelay;
        Dirty(ent);
    }

    public bool CanSpreadWeedsPopup(Entity<MapGridComponent> grid, Vector2 tile, EntityUid? user, EntityUid? spreadFrom, bool semiWeedable = false, bool source = false)
    {
        var tileIndex = tile.Floored();
        if (BlocksCavernAccess(grid.Owner, tileIndex, user))
            return false;

        if (!_mapSystem.TryGetTileRef(grid, grid, tileIndex, out var tileRef) ||
            !_tile.TryGetDefinition(tileRef.Tile.TypeId, out var tileDef) ||
            tileDef.ID == ContentTileDefinition.SpaceID ||
            tileDef is ContentTileDefinition { MapAtmosphere: true } || // lattice and space plating are open to space
            tileDef is ContentTileDefinition { WeedsSpreadable: false } &&
            !(tileDef is ContentTileDefinition { SemiWeedable: true } && semiWeedable)
            )
        {
            GenericPopup();
            return false;
        }

        // WOLFGATE: areas are cut; weeds grow anywhere weedable
        if (spreadFrom is { } spreadOrigin && !TerminatingOrDeleted(spreadOrigin))
        {
            var originPos = _transform.GetMoverCoordinates(spreadOrigin).Position;
            var direction = (tile - originPos).Normalized();
            if (_directionBlocker.IsDirectionBlocked(spreadOrigin, direction))
                return false;
        }

        var targetTileAnchored = _mapSystem.GetAnchoredEntities(grid, grid, tileIndex);
        while (targetTileAnchored.MoveNext(out var uid))
        {
            if (_blockWeedsQuery.HasComp(uid))
                return false;

            if (source && HasComp<XenoResinHoleComponent>(uid))
                return false;
        }

        return true;

        void GenericPopup()
        {
            if (user == null)
                return;

            var msg = Loc.GetString("cm-xeno-construction-failed-weeds");
            _popup.PopupClient(msg, user.Value, user.Value, PopupType.SmallCaution);
        }
    }

    /// <summary>Keep both sides of cavern entrances free of hive growth, including pre-existing weed beds.</summary>
    public bool BlocksCavernAccess(EntityCoordinates target, EntityUid? user)
    {
        return _transform.GetGrid(target) is { } grid && TryComp<MapGridComponent>(grid, out var map) &&
               BlocksCavernAccess(grid, _mapSystem.TileIndicesFor(grid, map, target), user);
    }

    /// <summary>Automatic spread and placement previews have no user to notify.</summary>
    public bool BlocksCavernAccess(EntityUid grid, Vector2i tile, EntityUid? user)
    {
        if (!_stairs.IsNearOpening(grid, tile))
            return false;

        if (user is { } recipient)
            _popup.PopupEntity(Loc.GetString("wg-xeno-cavern-access"), recipient, recipient, PopupType.SmallCaution);

        return true;
    }

    public bool CanPlaceWeedsPopup(EntityUid xeno,
        Entity<MapGridComponent> grid,
        EntityCoordinates coordinates,
        bool limitDistance,
        EntityCoordinates? popupAt = null)
    {
        if (BlocksCavernAccess(coordinates, xeno))
            return false;

        if (_rmcMap.HasAnchoredEntityEnumerator<XenoWeedsComponent>(coordinates, out var oldWeeds))
        {
            if (oldWeeds.Comp.IsSource)
            {
                _popup.PopupClient("There's a pod here already!", oldWeeds, xeno, PopupType.SmallCaution);
                return false;
            }

            if (oldWeeds.Comp.BlockOtherWeeds)
            {
                _popup.PopupClient("These weeds are too strong to plant a node on!",
                    oldWeeds,
                    xeno,
                    PopupType.SmallCaution);
                return false;
            }
        }

        if (limitDistance && !HasWeedsNearby(grid, coordinates))
        {
            _popup.PopupClient("We can only plant weed nodes near other weed nodes our hive owns!",
                popupAt ?? xeno.ToCoordinates(),
                xeno,
                PopupType.SmallCaution);
            return false;
        }

        var entities = _mapSystem.GetAnchoredEntities(grid, _mapSystem.CoordinatesToTile(grid, grid, coordinates));
        {
            foreach (var entity in entities)
            {
                // WOLFGATE: RMC reactor-powered lights are cut
                if (!HasComp<ClimbableComponent>(entity) ||
                    HasComp<BarricadeComponent>(entity) ||
                    _tags.HasTag(entity, PlatformTag))
                    continue;

                _popup.PopupClient(Loc.GetString("rmc-xeno-weeds-blocked"), popupAt ?? xeno.ToCoordinates(), xeno, PopupType.SmallCaution);
                return false;
            }
        }

        return true;
    }

    public void UpdateQueued(EntityUid update)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(update);
    }

    public Entity<XenoWeedsComponent> AssignSource(Entity<XenoWeedsComponent?> weeds, Entity<XenoWeedsComponent?> source)
    {
        weeds.Comp ??= EnsureComp<XenoWeedsComponent>(weeds);
        weeds.Comp.IsSource = false;
        weeds.Comp.Source = source;
        Dirty(weeds);

        if (Resolve(source, ref source.Comp, false))
        {
            source.Comp.Spread.Add(weeds);
            Dirty(source);
        }

        return (weeds, weeds.Comp);
    }

    public override void Update(float frameTime)
    {
        try
        {
            foreach (var mobId in _toUpdate)
            {
                UpdateQueued(mobId);
            }
        }
        finally
        {
            _toUpdate.Clear();
        }

        // Damage for not being over weeds
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<DamageOffWeedsComponent, DamageableComponent>();
        while (query.MoveNext(out var uid, out var damage, out var damageable))
        {
            if ((TryComp(uid, out AffectableByWeedsComponent? affected) && affected.OnXenoWeeds) ||
                HasComp<InXenoTunnelComponent>(uid))
            {
                if (damage.DamageAt != null)
                {
                    damage.DamageAt = null;
                    Dirty(uid, damage);
                }

                continue;
            }

            if (damage.DamageAt == null)
            {
                damage.DamageAt = time + damage.Every;
                Dirty(uid, damage);
            }

            if (time < damage.DamageAt)
                continue;

            damage.DamageAt = time + damage.Every;

            if (_container.TryGetContainingContainer((uid, null), out var container) &&
                _xenoQuery.HasComp(container.Owner))
            {
                continue;
            }

            if (!damage.RestingStopsDamage ||
                !HasComp<XenoRestingComponent>(uid))
            {
                _damageable.TryChangeDamage(uid, damage.Damage, damageable: damageable);
            }
        }
    }
}

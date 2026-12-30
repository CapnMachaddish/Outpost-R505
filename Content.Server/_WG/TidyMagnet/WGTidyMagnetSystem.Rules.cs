using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Explosion.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.LandMines;
using Content.Server.Light.Components;
using Content.Server.Nuke;
using Content.Server.Nutrition.Components;
using Content.Server.Objectives.Components.Targets;
using Content.Server.Power.Components;
using Content.Shared._WG.AsteroidMining;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.TidyMagnet;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Cargo.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Conveyor;
using Content.Shared.Explosion.Components;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.IgnitionSource.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Light.Components;
using Content.Shared.Materials;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Nuke;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.Placeable;
using Content.Shared.Smoking;
using Content.Shared.Storage;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Tiles;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.TidyMagnet;

/// <summary>What a tidy magnet does with an item: where it lies, what it is, what the rules say, and who is near it.</summary>
public sealed partial class WGTidyMagnetSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";
    private static readonly ProtoId<TagPrototype> SurgeryToolTag = "SurgeryTool";

    /// <summary>Tool qualities that make an item a tool to people.</summary>
    private static readonly string[] WorkQualities =
    {
        "Anchoring", "Applicating", "Axing", "Cutting", "Digging", "Hammering", "Prying", "Pulsing", "Sawing", "Screwing",
        "Welding",
    };

    /// <summary>Slots things are carried in rather than worn.</summary>
    private const SlotFlags CarrySlots = SlotFlags.BACK | SlotFlags.BELT | SlotFlags.SUITSTORAGE | SlotFlags.POCKET |
                                         SlotFlags.IDCARD | SlotFlags.WALLET;

    /// <summary>Damage of a hit from which something that is no tool counts as a weapon.</summary>
    private const int WeaponDamage = 12;

    /// <summary>How deep into an item's containers the checks look, such as a mouse in a bag in a duffel bag.</summary>
    private const int MaxDepth = 5;

    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _bodies = new();
    private readonly List<MapCoordinates> _people = new();

    /// <summary>Tiles looked at since the last scan, and whether they are floor to drop things on.</summary>
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), bool> _bareFloors = new();

    /// <summary>The kinds a prototype decides: all but Trash, whose tag comes and goes as things are used up.</summary>
    private readonly Dictionary<string, WGTidyKinds> _kinds = new();

    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<PullableComponent> _pullableQuery;
    private EntityQuery<SolutionComponent> _solutionQuery;
    private EntityQuery<TransformComponent> _xformQuery;

    private void InitializeRules()
    {
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _pullableQuery = GetEntityQuery<PullableComponent>();
        _solutionQuery = GetEntityQuery<SolutionComponent>();
        _xformQuery = GetEntityQuery<TransformComponent>();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _kinds.Clear();
        ForgetVerdicts();
    }

    /// <summary>Has every magnet put every item to its rules again, after something changed what they say.</summary>
    private void ForgetVerdicts()
    {
        var query = AllEntityQuery<WGTidyMagnetComponent>();
        while (query.MoveNext(out var magnet))
        {
            ForgetVerdicts(magnet);
        }

        foreach (var pile in _piles.Values)
        {
            ForgetVerdicts(pile);
        }
    }

    private static void ForgetVerdicts(WGTidyMagnetComponent magnet)
    {
        foreach (var seen in magnet.Seen.Values)
        {
            seen.Verdict = null;
        }
    }

    private static void ForgetVerdicts(WGTidyPile pile)
    {
        foreach (var seen in pile.Items.Values)
        {
            seen.Verdict = null;
        }
    }

    /// <summary>The radius that takes in the whole area, in metres.</summary>
    private static float AreaRange(WGTidyMagnetSettings settings)
    {
        if (!settings.Rectangle)
            return settings.Reach;

        var width = Math.Max(settings.West, settings.East) + 1f;
        var height = Math.Max(settings.South, settings.North) + 1f;
        return MathF.Sqrt(width * width + height * height);
    }

    /// <summary>
    /// Whether an item lies loose in the magnet's area: on the floor of its own grid, or outside its ship. Gives the
    /// place it lies in, in the grid's coordinates.
    /// </summary>
    private bool InArea(Entity<WGTidyMagnetComponent, TransformComponent> ent, WGHullTidyMagnetComponent? hull,
        Entity<MapGridComponent> grid, TidyTarget target, EntityUid item, out Vector2 position)
    {
        position = default;
        var (_, magnet, xform) = ent;
        if (!_xformQuery.TryComp(item, out var itemXform))
            return false;

        // What is on the target already is where it belongs. First, since a full pile is most of what a scan finds.
        var onGrid = itemXform.ParentUid == grid.Owner;
        if (onGrid && itemXform.LocalPosition.Floored() == target.Tile)
            return false;

        if (itemXform.Anchored || itemXform.MapID != xform.MapID ||
            !_physicsQuery.TryComp(item, out var physics) || physics.BodyStatus != BodyStatus.OnGround ||
            physics.BodyType == BodyType.Static ||
            _pullableQuery.TryComp(item, out var pullable) && pullable.BeingPulled ||
            HasComp<ThrownItemComponent>(item) || HasComp<JointComponent>(item))
            return false;

        if (!onGrid && (hull == null || itemXform.ParentUid != xform.MapUid))
            return false;

        position = onGrid
            ? itemXform.LocalPosition
            : _map.WorldToLocal(grid, grid.Comp, _transform.GetWorldPosition(itemXform));

        var tile = position.Floored();
        if (magnet.Settings.Rectangle && hull == null)
        {
            var offset = tile - _map.LocalToTile(grid, grid.Comp, xform.Coordinates);
            if (offset.X < -magnet.Settings.West || offset.X > magnet.Settings.East ||
                offset.Y < -magnet.Settings.South || offset.Y > magnet.Settings.North)
                return false;
        }
        else if (Vector2.DistanceSquared(position, xform.LocalPosition) > magnet.Settings.Reach * magnet.Settings.Reach)
        {
            return false;
        }

        return hull == null ? OnBareFloor(grid, tile) : IsOutside(hull, grid, item, onGrid, tile, position);
    }

    /// <summary>Whether a tile is floor to drop things on: no table, rack, conveyor or cargo pallet stands there.</summary>
    private bool OnBareFloor(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_bareFloors.TryGetValue((grid, tile), out var bare))
            _bareFloors[(grid, tile)] = bare = FindBareFloor(grid, tile);

        return bare;
    }

    private bool FindBareFloor(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, grid.Comp, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<PlaceableSurfaceComponent>(uid) || HasComp<ConveyorComponent>(uid) || HasComp<CargoPalletComponent>(uid))
                return false;
        }

        return true;
    }

    /// <summary>
    /// What the magnet's settings and rules make of an item. An item of two kinds is only taken if both are on in the
    /// window, and no rule reaches the items <see cref="IsProtected"/> names.
    /// </summary>
    internal WGTidyVerdict Judge(WGTidyMagnetComponent magnet, EntityUid item)
    {
        var leave = new WGTidyVerdict(WGTidyAction.Leave, false, 0f);
        var kinds = CachedKinds(item);
        if ((kinds & ~magnet.Settings.Kinds) != 0 || _whitelist.IsBlacklistPass(magnet.Blacklist, item) ||
            HasComp<UnremoveableComponent>(item) || IsProtected(item, 0) ||
            !_prototypes.TryIndex(magnet.Rules, out var rules))
            return leave;

        var facts = new TidyFacts(kinds, (float) _pricing.GetPrice(item));
        var lasers = LasersOn(magnet);
        var trash = false;
        foreach (var rule in rules.Rules)
        {
            if (!Fits(rule, item, ref facts))
                continue;

            // With the laser off, its rules are passed over and a later one decides. It is still trash.
            if (rule.Action == WGTidyAction.Laser && !lasers)
            {
                trash = true;
                continue;
            }

            var mayDispose = rule.Action switch
            {
                WGTidyAction.Leave => false,
                WGTidyAction.Pile => rule.Overflow,
                _ => true,
            };
            if (rule.Action != WGTidyAction.Pile || !mayDispose || trash || rule.UnpricedIsZero || IsPriced(item, facts.Price))
                return new WGTidyVerdict(rule.Action, mayDispose, facts.Price);

            // Nobody knows what it is worth, so it stays, or if the rules let it go, goes after everything with a price.
            return new WGTidyVerdict(rule.Action, rules.UnpricedOverflow, float.MaxValue);
        }

        return leave;
    }

    /// <summary>
    /// Whether anything says what an item is worth. A price of 0 counts only if the item's own price component says 0 for
    /// selling and buying; else it is 0 because nothing sets it, or because something forbids selling it.
    /// </summary>
    private bool IsPriced(EntityUid item, float price)
    {
        return price > 0f ||
               TryComp<StaticPriceComponent>(item, out var fixedPrice) && fixedPrice is { Price: <= 0, VendPrice: <= 0 } ||
               TryComp<StackPriceComponent>(item, out var stackPrice) && stackPrice is { Price: <= 0, VendPrice: <= 0 };
    }

    /// <summary>Whether an item meets every condition of a rule. What takes long to find out is asked last, and once.</summary>
    private bool Fits(WGTidyRule rule, EntityUid item, ref TidyFacts facts)
    {
        if (rule.Kinds != WGTidyKinds.None && (facts.Kinds & rule.Kinds) == 0 ||
            rule.OnlyKinds != WGTidyKinds.None && (facts.Kinds & ~rule.OnlyKinds) != 0)
            return false;

        // Not a price that says anything, so no limit is met.
        var maxPrice = rule.Action == WGTidyAction.Laser && _laserMaxPrice >= 0f ? _laserMaxPrice : rule.MaxPrice;
        if (rule.MinPrice is { } min && !(facts.Price >= min) || maxPrice is { } max && !(facts.Price <= max))
            return false;

        if (rule.Prototypes != null && (Prototype(item)?.ID is not { } id || !rule.Prototypes.Contains(id)))
            return false;

        if (rule.Whitelist != null && !_whitelist.IsValid(rule.Whitelist, item) ||
            rule.Blacklist != null && _whitelist.IsValid(rule.Blacklist, item))
            return false;

        if (rule.HoldsItems is { } holds && holds != (facts.HoldsItems ??= HoldsItems(item)))
            return false;

        return rule.UsedUp is not { } used || used == (facts.UsedUp ??= IsUsedUp(item));
    }

    /// <summary>
    /// Whether the magnet may take an item it has a verdict on: not held by another magnet, and allowed down the disposal
    /// unit if that is the target.
    /// </summary>
    private bool Wanted(WGTidyMagnetComponent magnet, EntityUid item, WGTidyVerdict verdict, TidyTarget target)
    {
        if (verdict.Action == WGTidyAction.Leave ||
            HasComp<WGOreMagnetPulledComponent>(item) && !magnet.Pulling.ContainsKey(item))
            return false;

        return verdict.Action == WGTidyAction.Laser || target.Kind != TidyTargetKind.Disposal || verdict.MayDispose;
    }

    /// <summary>Whether there are other items inside an item. Its liquids are entities too, and don't count.</summary>
    private bool HoldsItems(EntityUid item)
    {
        if (!TryComp<ContainerManagerComponent>(item, out var containers))
            return false;

        foreach (var container in _container.GetAllContainers(item, containers))
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (!_solutionQuery.HasComp(contained))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether nothing is left of an item but its shell: no items, liquid or rounds inside, not sealed, not written on,
    /// no light left in it, not still to be smoked or struck.
    /// </summary>
    private bool IsUsedUp(EntityUid item)
    {
        if (HoldsItems(item) ||
            TryComp<OpenableComponent>(item, out var openable) && !openable.Opened ||
            TryComp<PaperComponent>(item, out var paper) && (paper.Content.Length > 0 || paper.StampedBy.Count > 0) ||
            TryComp<BallisticAmmoProviderComponent>(item, out var rounds) && rounds.Count > 0 ||
            TryComp<CartridgeAmmoComponent>(item, out var cartridge) && !cartridge.Spent ||
            TryComp<SmokableComponent>(item, out var smoke) && smoke.State != SmokableState.Burnt ||
            TryComp<MatchstickComponent>(item, out var match) && match.State != SmokableState.Burnt ||
            TryComp<ExpendableLightComponent>(item, out var light) && light.CurrentState != ExpendableLightState.Dead)
            return false;

        if (!TryComp<SolutionContainerManagerComponent>(item, out var solutions))
            return true;

        // Wrappers, butts and paper have a taste for the species that can eat them, which is nothing to anybody else.
        var taste = TryComp<FoodComponent>(item, out var food) && (food.RequiresSpecialDigestion || HasComp<PaperComponent>(item))
            ? food.Solution
            : null;
        foreach (var (name, solution) in _solutions.EnumerateSolutions(solutions))
        {
            if (name != taste && solution.Volume > 0)
                return false;
        }

        // The ones not made yet were just read as data, so none has to be made for this.
        foreach (var (name, solution) in _solutions.EnumerateSolutions((item, solutions), wgMake: false))
        {
            if (name != taste && solution.Comp.Solution.Volume > 0)
                return false;
        }

        return true;
    }

    /// <summary><see cref="KindsOf"/>, worked out once for each prototype.</summary>
    private WGTidyKinds CachedKinds(EntityUid item)
    {
        if (Prototype(item)?.ID is not { } id)
            return KindsOf(item);

        if (!_kinds.TryGetValue(id, out var kinds))
            _kinds[id] = kinds = FixedKinds(item);

        return WithTrash(item, kinds);
    }

    private WGTidyKinds WithTrash(EntityUid item, WGTidyKinds kinds)
    {
        if (_tag.HasTag(item, TrashTag))
            kinds |= WGTidyKinds.Trash;

        return kinds == WGTidyKinds.None ? WGTidyKinds.Other : kinds;
    }

    /// <summary>
    /// Every kind an item is, or <see cref="WGTidyKinds.Other"/> if it is none of them. Many components sit on things
    /// their name doesn't suit: moths can eat cloth and paper, cash and meat are materials, a rifle can be worn and a
    /// full bottle rolls dough. Each check leaves those out, so that a kind is what its label in the window says.
    /// </summary>
    public WGTidyKinds KindsOf(EntityUid item)
    {
        return WithTrash(item, FixedKinds(item));
    }

    private WGTidyKinds FixedKinds(EntityUid item)
    {
        var kinds = WGTidyKinds.None;
        var paper = HasComp<PaperComponent>(item);
        if (paper)
            kinds |= WGTidyKinds.Papers;

        var food = HasComp<DrinkComponent>(item) ||
                   !paper && TryComp<FoodComponent>(item, out var edible) && !edible.RequiresSpecialDigestion;
        if (food)
            kinds |= WGTidyKinds.Food;

        var tool = IsWorkTool(item);
        if (tool)
            kinds |= WGTidyKinds.Tools;

        if (IsWeapon(item, food, tool))
            kinds |= WGTidyKinds.Weapons;

        if (IsClothing(item))
            kinds |= WGTidyKinds.Clothing;

        if (HasComp<FloorTileComponent>(item) || HasComp<CablePlacerComponent>(item) ||
            !food && HasComp<MaterialComponent>(item) && !HasComp<CashComponent>(item))
            kinds |= WGTidyKinds.Materials;

        return kinds;
    }

    /// <summary>Whether an item does a tool's or a surgeon's work. Slicing, rolling and honking alone don't count.</summary>
    private bool IsWorkTool(EntityUid item)
    {
        if (_tag.HasTag(item, SurgeryToolTag))
            return true;

        if (!TryComp<ToolComponent>(item, out var tool))
            return false;

        foreach (var quality in WorkQualities)
        {
            if (_tool.HasQuality(item, quality, tool))
                return true;
        }

        return false;
    }

    /// <summary>Whether an item is a gun, ammunition, a grenade, or hits hard and is made for little else.</summary>
    private bool IsWeapon(EntityUid item, bool food, bool tool)
    {
        if (HasComp<GunComponent>(item) || HasComp<CartridgeAmmoComponent>(item) ||
            HasComp<BallisticAmmoProviderComponent>(item) || HasComp<OnUseTimerTriggerComponent>(item) ||
            !food && HasComp<AmmoComponent>(item))
            return true;

        // A crowbar hurts, but it is a tool; so do toolboxes and gas tanks.
        if (tool || HasComp<StorageComponent>(item) || HasComp<GasTankComponent>(item))
            return false;

        return TryComp<MeleeWeaponComponent>(item, out var melee) && melee.Damage.GetTotal() >= WeaponDamage ||
               TryComp<ItemToggleMeleeWeaponComponent>(item, out var toggled) &&
               toggled.ActivatedDamage is { } hit && hit.GetTotal() >= WeaponDamage;
    }

    /// <summary>
    /// Whether an item is worn. What only goes on the back, belt or in a pocket counts if it is a bag or a suit, not if
    /// it is a gun, a gas tank or a PDA. Cigarettes don't count.
    /// </summary>
    private bool IsClothing(EntityUid item)
    {
        if (!TryComp<ClothingComponent>(item, out var clothing) || HasComp<SmokableComponent>(item))
            return false;

        return (clothing.Slots & ~CarrySlots) != SlotFlags.NONE || HasComp<ModSuitComponent>(item) ||
               HasComp<StorageComponent>(item) && !HasComp<GunComponent>(item);
    }

    /// <summary>
    /// Whether an item, or anything inside it, is one no tidy magnet moves: somebody or a part of them, something a
    /// player can take over, a live explosive, or an objective.
    /// </summary>
    private bool IsProtected(EntityUid uid, int depth)
    {
        if (HasComp<MobStateComponent>(uid) || HasComp<BodyComponent>(uid) || HasComp<BodyPartComponent>(uid) ||
            HasComp<OrganComponent>(uid) || HasComp<ActorComponent>(uid) ||
            TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind ||
            HasComp<GhostRoleComponent>(uid) || HasComp<GhostTakeoverAvailableComponent>(uid) ||
            HasComp<ToggleableGhostRoleComponent>(uid) ||
            HasComp<ActiveTimerTriggerComponent>(uid) || HasComp<LandMineComponent>(uid) ||
            HasComp<TriggerOnProximityComponent>(uid) ||
            HasComp<NukeComponent>(uid) || HasComp<NukeDiskComponent>(uid) || HasComp<StealTargetComponent>(uid))
            return true;

        // Too deep to be sure of, so it stays.
        if (depth >= MaxDepth)
            return true;

        if (!TryComp<ContainerManagerComponent>(uid, out var containers))
            return false;

        foreach (var container in _container.GetAllContainers(uid, containers))
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (IsProtected(contained, depth + 1))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Lists the people in range: anyone a player is in, and every body with a face, so the belongings of the dead and
    /// of the disconnected are left beside them. For a ship's magnet, only the ones outside.
    /// </summary>
    private void GatherPeople(MapCoordinates origin, float range, WGHullTidyMagnetComponent? hull, Entity<MapGridComponent> grid)
    {
        _people.Clear();
        var actors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != origin.MapId || HasComp<GhostComponent>(uid))
                continue;

            var position = _transform.GetMapCoordinates(uid, xform);
            if ((position.Position - origin.Position).LengthSquared() <= range * range && !IsAboard(hull, grid, uid))
                _people.Add(position);
        }

        _bodies.Clear();
        Lookups++;
        _lookup.GetEntitiesInRange(origin, range, _bodies, LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate);
        foreach (var (uid, _) in _bodies)
        {
            if (!IsAboard(hull, grid, uid))
                _people.Add(_transform.GetMapCoordinates(uid));
        }
    }

    /// <summary>Whether one of the people last gathered is within range of an item.</summary>
    private bool NearPeople(EntityUid item, float range)
    {
        return _people.Count > 0 && NearPeople(_transform.GetMapCoordinates(item).Position, range);
    }

    private bool NearPeople(Vector2 position, float range)
    {
        foreach (var person in _people)
        {
            if ((person.Position - position).LengthSquared() <= range * range)
                return true;
        }

        return false;
    }

    /// <summary>What has been found out about an item while the rules are read.</summary>
    private struct TidyFacts(WGTidyKinds kinds, float price)
    {
        public readonly WGTidyKinds Kinds = kinds;
        public readonly float Price = price;
        public bool? HoldsItems;
        public bool? UsedUp;
    }
}

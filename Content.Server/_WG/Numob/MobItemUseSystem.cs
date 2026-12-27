using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.NPC.Pathfinding;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Storage;
using Content.Server.EntityEffects.EffectConditions;
using Content.Server.EntityEffects.Effects;
using Content.Shared.EntityEffects;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Whitelist;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Stack;
using Content.Shared.Stacks;
using Content.Server.Storage.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Lock;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Content.Shared.Damage;
using Content.Server.Medical.Components;
using Content.Server.PowerCell;
using Content.Shared._Onyx.Medical.Tourniquet;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Prototypes;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Medical;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Cabinet;
using Content.Shared.Interaction;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Wall;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map.Components;
using Content.Server.Medical;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Numob;

/// <summary>Finds items a mob carries or sees that pass a whitelist. Rejects and search holds live in <see cref="MobErrandSystem"/>.</summary>
public sealed partial class MobItemUseSystem : EntitySystem
{
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HealingSystem _healing = default!;
    [Dependency] private WoundHealingSystem _woundHealing = default!;
    [Dependency] private WoundBleedingSystem _bleeding = default!;
    [Dependency] private TourniquetSystem _tourniquets = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private EntityStorageSystem _entityStorage = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private MobSupplySystem _supply = default!;
    [Dependency] private MobHazardSystem _hazard = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private MobRoomsSystem _rooms = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private const int SearchDepth = 2;
    private readonly HashSet<Entity<ItemComponent>> _items = new();
    private readonly HashSet<Entity<MobStateComponent>> _bodies = new();

    /// <summary>One of each conjured medicine, kept off the map (<see cref="MobItemUseComponent.ConjureTreatment"/>).</summary>
    private readonly Dictionary<EntProtoId, EntityUid> _conjured = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _conjured.Clear();
        });

        SubscribeLocalEvent<HyposprayComponent, MobItemCandidateEvent>(OnHyposprayCandidate);
        SubscribeLocalEvent<HealingComponent, MobItemCandidateEvent>(OnHealingCandidate);
        SubscribeLocalEvent<TourniquetComponent, MobItemCandidateEvent>(OnTourniquetCandidate);
        SubscribeLocalEvent<GasTankComponent, MobItemCandidateEvent>(OnGasTankCandidate);
        SubscribeLocalEvent<DefibrillatorComponent, MobItemCandidateEvent>(OnDefibrillatorCandidate);
    }

    /// <summary>A defibrillator with no charge for a shock is no use.</summary>
    private void OnDefibrillatorCandidate(Entity<DefibrillatorComponent> ent, ref MobItemCandidateEvent args)
    {
        if (!_powerCell.HasActivatableCharge(ent) || !_powerCell.HasDrawCharge(ent))
            args.Cancelled = true;
    }

    /// <summary>A tank the mob breathes from or wears in a slot is its air, never a club.</summary>
    private void OnGasTankCandidate(Entity<GasTankComponent> ent, ref MobItemCandidateEvent args)
    {
        if (ent.Comp.IsConnected
            || Transform(ent).ParentUid == args.User && _inventory.TryGetContainingSlot(ent.Owner, out _))
            args.Cancelled = true;
    }

    /// <summary>True when the mob holds or wears an item that passes the whitelist, whether or not it uses items.</summary>
    public bool Carries(EntityUid uid, EntityWhitelist whitelist)
    {
        return Search((uid, CompOrNull<MobItemUseComponent>(uid)), new MobItemQuery(whitelist, MobItemSources.Carried), out _);
    }

    /// <summary>Skips a healing item that treats nothing the patient has, or in a bleed search stops no bleed.</summary>
    private void OnHealingCandidate(Entity<HealingComponent> ent, ref MobItemCandidateEvent args)
    {
        // A dressing already on a wound it can do no more for, such as a bandaged arterial bleed, leaves the bleed to
        // a tourniquet.
        var patient = args.Query.Patient ?? args.User;
        if (args.Query.BleedOnly
            ? ent.Comp.BloodlossModifier >= 0f || HasComp<WoundHostComponent>(patient) && !Treats(ent.Comp, patient)
            : !Treats(ent.Comp, patient))
            args.Cancelled = true;
    }

    /// <summary>A tourniquet is only for a bleed a dressing can't stop, on a limb not yet tied off.</summary>
    private void OnTourniquetCandidate(Entity<TourniquetComponent> ent, ref MobItemCandidateEvent args)
    {
        if (!args.Query.BleedOnly || !NeedsTourniquet(args.Query.Patient ?? args.User))
            args.Cancelled = true;
    }

    /// <summary>Whether a limb of the body bleeds in a way only a tourniquet stops.</summary>
    public bool NeedsTourniquet(EntityUid body)
    {
        foreach (var (part, _) in _body.WgSeverable(body))
        {
            if (_bleeding.HasUndressableBleed(part) && !_bleeding.IsTiedOff(part))
                return true;
        }

        return false;
    }

    /// <summary>Whether the body is losing blood.</summary>
    public bool IsBleeding(EntityUid uid)
    {
        return TryComp<BloodstreamComponent>(uid, out var blood) && blood.BleedAmount > 0f;
    }

    /// <summary>
    /// Whether the item would treat the body: a wound host by the healing system's own wound check, any other body by
    /// its damage container and a damage type the item heals that the body has.
    /// </summary>
    public bool Treats(HealingComponent healing, EntityUid patient)
    {
        if (!TryComp<DamageableComponent>(patient, out var damageable))
            return false;
        Entity<DamageableComponent> body = (patient, damageable);
        if (HasComp<WoundHostComponent>(body))
            return _healing.IsWoundDamaged(body, healing, null);

        if (healing.DamageContainers is { } containers && body.Comp.DamageContainerID is { } container
            && !containers.Contains(container))
            return false;

        foreach (var (type, amount) in healing.Damage.DamageDict)
        {
            if (amount < 0 && body.Comp.Damage.DamageDict.TryGetValue(type, out var has) && has > 0)
                return true;
        }

        return healing.ModifyBloodLevel > 0;
    }

    private void OnHyposprayCandidate(Entity<HyposprayComponent> ent, ref MobItemCandidateEvent args)
    {
        var patient = args.Query.Patient ?? args.User;
        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.SolutionName, out _, out var solution)
            || solution.Volume <= 0
            || NoRoomFor(patient, FixedPoint2.Min(ent.Comp.TransferAmount, solution.Volume))
            || !Heals(solution, patient)
            || StillWorking(patient, solution))
            args.Cancelled = true;
    }

    /// <summary>Whether the patient's blood has too little room left for the dose, which would be lost.</summary>
    private bool NoRoomFor(EntityUid patient, FixedPoint2 dose)
    {
        return _solutions.TryGetInjectableSolution(patient, out _, out var blood) && blood.AvailableVolume < dose;
    }

    /// <summary>Whether a reagent of this dose is still in the patient's blood, so the last dose has yet to work.</summary>
    private bool StillWorking(EntityUid patient, Solution dose)
    {
        if (!TryComp<BloodstreamComponent>(patient, out var blood)
            || !_solutions.TryGetSolution(patient, blood.ChemicalSolutionName, out _, out var chemicals))
            return false;

        foreach (var (reagent, _) in dose.Contents)
        {
            if (chemicals.ContainsReagent(reagent))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the reagents' health effects on the patient, weighted by quantity, heal on balance, so a hypo of toxin
    /// is never taken for medicine. Effects that need a reagent threshold, such as an overdose, are left out, as are
    /// effects whose other conditions the patient fails, such as one for another species' organs.
    /// </summary>
    private bool Heals(Solution solution, EntityUid patient)
    {
        _metabolizers.Clear();
        if (TryComp<BodyComponent>(patient, out var body))
            _metabolizers.AddRange(_body.GetBodyOrganEntityComps<MetabolizerComponent>((patient, body)));

        var total = 0f;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (!_proto.TryIndex<ReagentPrototype>(reagent.Prototype, out var prototype)
                || prototype.Metabolisms == null)
                continue;

            foreach (var (group, entry) in prototype.Metabolisms)
            {
                var organ = Metabolizer(group);
                foreach (var effect in entry.Effects)
                {
                    if (Overdose(effect) || !Applies(effect, patient, organ, quantity, prototype))
                        continue;

                    var damage = effect switch
                    {
                        HealthChange health => health.Damage.GetTotal().Float(),
                        EvenHealthChange even => even.Damage.Values.Sum(amount => amount.Float()),
                        _ => 0f,
                    };

                    total += damage * quantity.Float();
                }
            }
        }

        return total < 0f;
    }

    private readonly List<Entity<MetabolizerComponent, OrganComponent>> _metabolizers = new();

    /// <summary>The patient's organ that metabolizes this group, from <see cref="_metabolizers"/>.</summary>
    private EntityUid? Metabolizer(ProtoId<MetabolismGroupPrototype> group)
    {
        foreach (var organ in _metabolizers)
        {
            if (organ.Comp1.MetabolismGroups?.Any(entry => entry.Id == group) == true)
                return organ.Owner;
        }

        return null;
    }

    /// <summary>Whether the effect's conditions, all but reagent thresholds, hold for the patient.</summary>
    private bool Applies(EntityEffect effect, EntityUid patient, EntityUid? organ, FixedPoint2 quantity,
        ReagentPrototype reagent)
    {
        if (effect.Conditions == null)
            return true;

        // Only an organ can take the reagent in: a body without one gets no effect.
        if (organ == null)
            return false;

        var args = new EntityEffectReagentArgs(patient, EntityManager, organ, null, quantity, reagent, null, 1f);
        foreach (var condition in effect.Conditions)
        {
            if (condition is not ReagentThreshold && !condition.Condition(args))
                return false;
        }

        return true;
    }

    private static bool Overdose(EntityEffect effect)
    {
        if (effect.Conditions == null)
            return false;

        foreach (var condition in effect.Conditions)
        {
            if (condition is ReagentThreshold threshold && threshold.Min > 0)
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when the item is carried by the mob, lies loose or is in a supply point, so taking it robs no one.
    /// </summary>
    public bool IsFree(EntityUid uid, EntityUid item)
    {
        return Exists(item)
            && (!_container.IsEntityInContainer(item)
                || IsCarried(uid, item)
                || TryGetSupplyPoint(item, out var point) && _supply.MayUse(uid, point)
                || TryGetLooseStorage(item, out _)
                || TryGetFallen(item, out var holder) && holder != uid && _faction.IsEntityFriendly(uid, holder));
    }

    /// <summary>The loose bag or box nobody carries that the item is in, such as a toolbox on a table.</summary>
    public bool TryGetLooseStorage(EntityUid item, out EntityUid storage)
    {
        storage = default;
        if (!TryGetOuter(item, out var container)
            || !IsLooseStorage(container.Owner))
            return false;

        storage = container.Owner;
        return true;
    }

    /// <summary>What a hand reaches to take the item: its locker, loose bag, the one who carries it, or the item itself.</summary>
    public EntityUid ReachPoint(EntityUid item)
    {
        return TryGetOuter(item, out var container) ? container.Owner : item;
    }

    /// <summary>Whether the entity is a bag or box lying about, not anchored, worn or held.</summary>
    private bool IsLooseStorage(EntityUid uid)
    {
        return HasComp<StorageComponent>(uid)
               && HasComp<ItemComponent>(uid)
               && !HasComp<MobStateComponent>(uid)
               && !_container.IsEntityInContainer(uid)
               && Transform(uid) is { Anchored: false, GridUid: not null };
    }

    /// <summary>
    /// Takes the item into a free hand as a player would: out of the mob's own kit, a loose bag, a supply point it
    /// opens or a fallen ally's kit. The caller checks reach. False when it can't be had.
    /// </summary>
    public bool TryTake(EntityUid uid, EntityUid item)
    {
        if (_hands.IsHolding(uid, item, out _))
            return true;

        if (!IsCarried(uid, item) && (!_errands.Free(uid, item) || !IsFree(uid, item) || !OpenFor(uid, item)))
            return false;

        _mobInventory.FreeHand(uid, drop: false);
        if (_container.IsEntityInContainer(item))
            _mobInventory.Unstow(item);

        return _hands.TryPickupAnyHand(uid, item, checkActionBlocker: false, animate: false);
    }

    /// <summary>The mob that carries the item and is down or dead, so an ally may take the item from it.</summary>
    public bool TryGetFallen(EntityUid item, out EntityUid holder)
    {
        holder = default;
        if (!TryGetOuter(item, out var container)
            || !HasComp<MobStateComponent>(container.Owner)
            || _senses.IsFighting(container.Owner, false))
            return false;

        holder = container.Owner;
        return true;
    }

    /// <summary>Finds an item that passes the whitelist in the hands or on the body of another mob.</summary>
    public bool TryFindOn(Entity<MobItemUseComponent> ent, EntityWhitelist whitelist, EntityUid holder,
        out EntityUid item, EntityUid? patient = null)
    {
        var query = new MobItemQuery(whitelist, Patient: patient);
        foreach (var held in _hands.EnumerateHeld(holder))
        {
            if (!IsCandidate(ent.AsNullable(), query, held))
                continue;

            item = held;
            return true;
        }

        if (_inventory.TryGetContainerSlotEnumerator(holder, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                foreach (var worn in slot.ContainedEntities)
                {
                    if (TryFindInside(ent.AsNullable(), query, worn, SearchDepth, out item))
                        return true;
                }
            }
        }

        item = default;
        return false;
    }

    /// <summary>The supply point the item is stored in, directly or inside a box.</summary>
    public bool TryGetSupplyPoint(EntityUid item, out EntityUid point)
    {
        point = default;
        if (!TryGetOuter(item, out var container)
            || !_supply.IsPoint(container.Owner))
            return false;

        point = container.Owner;
        return true;
    }

    /// <summary>The item's outermost container, or false when it has none or is already deleted.</summary>
    private bool TryGetOuter(EntityUid item, [NotNullWhen(true)] out BaseContainer? container)
    {
        container = null;
        return TryComp(item, out TransformComponent? xform)
            && _container.TryGetOuterContainer(item, xform, out container);
    }

    /// <summary>
    /// Unlocks the storage the item is in and opens a closed locker, crate or wall cabinet. A locker or crate puts its
    /// contents on the floor. True when the item can be taken: it was in none, or the storage is unlocked and open.
    /// </summary>
    public bool OpenFor(EntityUid uid, EntityUid item)
    {
        if (!TryGetSupplyPoint(item, out var point))
            return true;

        if (!_supply.MayUse(uid, point))
            return false;

        if (_supply.IsLocked(point))
            _lock.Unlock(point, uid);

        if (HasComp<ItemCabinetComponent>(point) && TryComp<OpenableComponent>(point, out var openable))
            return OpenCabinet(uid, (point, openable));

        return !TryComp<EntityStorageComponent>(point, out var storage)
            || storage.Open
            || _entityStorage.TryOpenStorage(uid, point, true);
    }

    /// <summary>Opens a closed wall cabinet with the player's empty-hand click. True when it is open.</summary>
    public bool OpenCabinet(EntityUid uid, Entity<OpenableComponent> cabinet)
    {
        if (cabinet.Comp.Opened)
            return true;

        _interaction.InteractHand(uid, cabinet);
        // A click another system took, such as a lock's, still leaves it shut.
        if (!cabinet.Comp.Opened)
            _openable.TryOpen(cabinet, cabinet.Comp, uid);

        return cabinet.Comp.Opened;
    }

    /// <summary>
    /// Where a mob stands to use a supply point: its own spot, or for a wall cabinet the tile in front of it, since
    /// the wall's tile can't be walked.
    /// </summary>
    public EntityCoordinates PointSpot(EntityUid point)
    {
        var xform = Transform(point);
        if (!TryComp<WallMountComponent>(point, out var mount))
            return xform.Coordinates;

        // The tile it faces, unless something stands there: then the nearest free side that still reaches it.
        var direction = (mount.Direction + xform.LocalRotation).ToWorldVec();
        var front = xform.Coordinates.Offset(direction);
        if (!Blocked(front))
            return front;

        // A side tile first, which a hand surely reaches from; a corner only when both sides are taken. Never the far
        // side of the wall it hangs on.
        var near = _transform.ToMapCoordinates(front);
        var facing = new Vector2i((int) MathF.Round(direction.X), (int) MathF.Round(direction.Y));
        return _ai.TryFindStand(point, near, out var side, true, facing)
               || _ai.TryFindStand(point, near, out side, facing: facing)
            ? side
            : front;
    }

    /// <summary>Whether a mob can't stand on the tile at the coordinates.</summary>
    private bool Blocked(EntityCoordinates at)
    {
        return _transform.GetGrid(at) is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp)
               || _turf.IsTileBlocked(grid, _maps.TileIndicesFor(grid, gridComp, at), CollisionGroup.MobMask, gridComp);
    }

    /// <summary>
    /// How close to <see cref="TakeSpot"/> the walk has to end for a hand to reach the item: the full reach, or less
    /// for a supply point whose spot is off it, as a wall cabinet's.
    /// </summary>
    public float TakeRange(EntityUid item)
    {
        return TryGetSupplyPoint(item, out var point) ? PointRange(point) : SharedInteractionSystem.InteractionRange;
    }

    /// <summary>How close to <see cref="PointSpot"/> the walk has to end for a hand to reach into the point.</summary>
    public float PointRange(EntityUid point)
    {
        const float reach = SharedInteractionSystem.InteractionRange;
        if (!PointSpot(point).TryDistance(EntityManager, Transform(point).Coordinates, out var offset))
            return reach;

        // A corner spot is about 1.41 off: the walk must end near its centre for the hand to reach.
        return MathF.Max(0.1f, reach - offset - 0.2f);
    }

    /// <summary>
    /// Where the mob goes to take the item: the item, the spot to use the supply point that holds it
    /// (<see cref="PointSpot"/>) or the fallen mob that carries it.
    /// </summary>
    public EntityCoordinates TakeSpot(EntityUid item)
    {
        if (TryGetSupplyPoint(item, out var point))
            return PointSpot(point);

        if (TryGetFallen(item, out var holder))
            return Transform(holder).Coordinates;

        // An item in a bag has coordinates inside that bag, which no move can go to, so the spot is where it is on
        // the grid.
        return _ai.ToGridCoordinates(_transform.GetMapCoordinates(item));
    }

    /// <summary>
    /// A matching item in the nearest supply point on the mob's home grid, or its own grid. Only out of a fight.
    /// </summary>
    private bool SearchSupplies(Entity<MobItemUseComponent> ent, MobItemQuery query, MapCoordinates own,
        out EntityUid item, float? within = null)
    {
        item = default;
        var home = TryComp<MobLeashComponent>(ent, out var leash) && leash.HomeGrid != null
            ? leash.HomeGrid
            : Transform(ent).GridUid;
        if (home == null || ent.Comp.SupplyRange < 0f)
            return false;

        // Only out of a fight: a mob never walks off to a locker with a hostile known, an alert up or a hit just taken.
        // A wall cabinet is kit for emergencies: with no hostile known it still answers a need, such as a fire.
        var now = _timing.CurTime;
        var alerted = false;
        if (TryComp<MobSensesComponent>(ent, out var senses)
            && (senses.Hostile != null || now < senses.AlertUntil || now < senses.ThreatUntil))
        {
            if (senses.Hostile != null || query.Need == null)
                return false;
            alerted = true;
        }

        // 0 or less: any supply point in the mob's home area or on its grid.
        var nearest = ent.Comp.SupplyRange > 0f ? Math.Max(ent.Comp.SupplyRange, query.Range ?? 0f) : float.MaxValue;
        if (within is { } ceiling)
            nearest = MathF.Min(nearest, ceiling);
        var found = false;
        foreach (var point in _supply.GetPoints(home.Value))
        {
            // The list is made once: a point may be gone or moved off the grid since.
            if (!TryComp(point, out TransformComponent? xform)
                || _errands.Rejected(ent, point)
                || xform.GridUid != home
                || !_supply.IsPoint(point, xform)
                || alerted && !HasComp<ItemCabinetComponent>(point)
                || !_supply.MayUse(ent, point))
                continue;

            var position = _transform.GetMapCoordinates(point, xform);
            var straight = (position.Position - own.Position).Length();
            // One with no free tile to reach it from, such as a wall cabinet behind a table, can't be used.
            if (position.MapId != own.MapId
                || straight > nearest
                || _hazard.IsHazard(ent.Owner, xform.Coordinates)
                || Blocked(PointSpot(point)))
                continue;

            var distance = straight + _rooms.Detour(ent, own, position);
            if (distance > nearest
                || !_ai.IsInHome(ent, home, position)
                || !TryFindInside(ent.AsNullable(), query, point, SearchDepth, out var inside)
                || inside == point)
                continue;

            nearest = distance;
            item = inside;
            found = true;
        }

        return found;
    }

    /// <summary>
    /// Finds an item that passes the whitelist. A failed search is held back per mob and whitelist for the cooldown,
    /// which it starts unless <paramref name="remember"/> is false.
    /// </summary>
    public bool TryFindItem(
        Entity<MobItemUseComponent> ent,
        EntityWhitelist whitelist,
        bool allowGround,
        out EntityUid item,
        bool remember = true)
    {
        return TryFindItem(ent, new MobItemQuery(whitelist, allowGround ? MobItemSources.All : MobItemSources.Carried), out item, remember);
    }

    /// <summary>Finds an item for the query, held back per mob and whitelist like the whitelist overload.</summary>
    public bool TryFindItem(Entity<MobItemUseComponent> ent, MobItemQuery query, out EntityUid item, bool remember)
    {
        item = default;
        if (!_errands.MayRetry(ent, query.Whitelist))
            return false;

        if (TryFindItem(ent.Owner, query, out item))
            return true;

        if (remember)
            _errands.HoldRetry(ent, query.Whitelist, ent.Comp.Cooldown);

        return false;
    }

    /// <summary>Finds an item for the query, with no retry hold. The floor is only searched with the component.</summary>
    public bool TryFindItem(EntityUid uid, MobItemQuery query, out EntityUid item)
    {
        item = default;
        return TryComp<HandsComponent>(uid, out var hands)
               && hands.Count > 0
               && Search((uid, CompOrNull<MobItemUseComponent>(uid)), query, out item);
    }

    /// <summary>
    /// Checks held items, then worn items two levels deep, then the nearest visible floor item, which needs the
    /// component, each as the query's sources allow.
    /// </summary>
    private bool Search(Entity<MobItemUseComponent?> ent, MobItemQuery query, out EntityUid item)
    {
        if ((query.Sources & MobItemSources.Held) != 0)
        {
            foreach (var held in _hands.EnumerateHeld(ent.Owner))
            {
                if (!IsCandidate(ent, query, held))
                    continue;

                item = held;
                return true;
            }
        }

        if ((query.Sources & MobItemSources.Worn) != 0
            && _inventory.TryGetContainerSlotEnumerator(ent.Owner, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                foreach (var worn in slot.ContainedEntities)
                {
                    if (TryFindInside(ent, query, worn, SearchDepth, out item))
                        return true;
                }
            }
        }

        item = default;
        if ((query.Sources & MobItemSources.Ground) == 0 || ent.Comp is not { } comp)
            return false;

        return TryFindLoose((ent.Owner, comp), query, out item);
    }

    /// <summary>
    /// Finds the nearest visible floor item that passes the whitelist, else one in a supply point. With a range in
    /// the query it looks that far and needs no line of sight, for a mob that knows its home.
    /// </summary>
    public bool TryFindLoose(Entity<MobItemUseComponent> ent, MobItemQuery query, out EntityUid item)
    {
        item = default;
        var own = _transform.GetMapCoordinates(ent);
        var comp = ent.Comp;
        var range = query.Range;
        var nearest = range ?? comp.SearchRange;
        var found = false;
        _items.Clear();
        // A far look with no range of its own covers the mob's home area or grid.
        var home = range <= 0f;
        EntityUid? ship = null;
        MapCoordinates lookCentre;
        float lookRadius;
        if (home && _ai.TryGetHomeReach(ent, out var centre, out var reach))
        {
            nearest = float.MaxValue;
            (lookCentre, lookRadius) = (centre, reach);
        }
        // Aboard a ship the whole ship is searched.
        else if (range == null && _ai.TryGetShipReach(ent, out var onShip, out var shipCentre, out var shipReach))
        {
            home = false;
            ship = onShip;
            nearest = float.MaxValue;
            (lookCentre, lookRadius) = (shipCentre, shipReach);
        }
        else
        {
            home = false;
            if (range <= 0f)
                nearest = comp.SearchRange;

            (lookCentre, lookRadius) = (own, nearest);
        }

        _lookup.GetEntitiesInRange(lookCentre, lookRadius, _items, LookupFlags.Uncontained);
        foreach (var candidate in _items)
        {
            var position = _transform.GetMapCoordinates(candidate);
            // By the way it would walk on its home grid: a door on the way counts, a wall between counts more.
            var distance = (position.Position - own.Position).Length() + _rooms.Detour(ent, own, position);
            if (distance > nearest
                || _container.IsEntityInContainer(candidate)
                || !InPlace(ent, candidate, position, own, ship, range, home)
                || _hazard.IsHazard(ent.Owner, Transform(candidate).Coordinates))
                continue;

            var pick = candidate.Owner;
            if ((!_errands.Free(ent, candidate) || !IsCandidate(ent.AsNullable(), query, candidate))
                && !TryFindInLoose(ent, query, candidate, out pick))
                continue;

            nearest = distance;
            item = pick;
            found = true;
        }

        if ((query.Sources & MobItemSources.Fallen) != 0)
        {
            _bodies.Clear();
            _lookup.GetEntitiesInRange(lookCentre, lookRadius, _bodies);
            foreach (var body in _bodies)
            {
                var position = _transform.GetMapCoordinates(body);
                var distance = (position.Position - own.Position).Length();
                if (distance > nearest
                    || body.Owner == ent.Owner
                    || _mobState.IsAlive(body, body.Comp)
                    || !_faction.IsEntityFriendly(ent.Owner, body.Owner)
                    || !InPlace(ent, body, position, own, ship, range, home)
                    || !TryFindOn(ent, query, body, out var kit))
                    continue;

                nearest = distance;
                item = kit;
                found = true;
            }
        }

        // A nearer locker or crate beats a loose item further off.
        if (SearchSupplies(ent, query, own, out var stored, found ? nearest : null))
        {
            item = stored;
            return true;
        }

        return found;
    }

    /// <summary>Whether a loose thing lies where the search looks: aboard the ship, in sight or in the mob's home.</summary>
    private bool InPlace(EntityUid uid, EntityUid thing, MapCoordinates position, MapCoordinates own, EntityUid? ship,
        float? range, bool home)
    {
        return (ship == null || Transform(thing).GridUid == ship)
               && (ship != null || range != null || _senses.CanSee(own, position))
               && (!home || _ai.IsInHome(uid, Transform(thing).GridUid, position));
    }

    /// <summary>With the query's storage source, a matching item inside a loose bag or box, two levels deep.</summary>
    private bool TryFindInLoose(Entity<MobItemUseComponent> ent, MobItemQuery query, EntityUid storage, out EntityUid item)
    {
        item = default;
        return (query.Sources & MobItemSources.Storage) != 0
               && IsLooseStorage(storage)
               && TryFindInside(ent.AsNullable(), query, storage, SearchDepth, out item)
               && item != storage
               && _errands.Free(ent, item);
    }

    /// <summary>A matching item in a body's hands or worn kit, two levels deep, that no other mob is after.</summary>
    private bool TryFindOn(Entity<MobItemUseComponent> ent, MobItemQuery query, EntityUid body, out EntityUid item)
    {
        foreach (var held in _hands.EnumerateHeld(body))
        {
            if (IsCandidate(ent.AsNullable(), query, held) && _errands.Free(ent, held))
            {
                item = held;
                return true;
            }
        }

        if (_inventory.TryGetContainerSlotEnumerator(body, out var slots))
        {
            while (slots.MoveNext(out var slot))
            {
                foreach (var worn in slot.ContainedEntities)
                {
                    if (TryFindInside(ent.AsNullable(), query, worn, SearchDepth, out item) && _errands.Free(ent, item))
                        return true;
                }
            }
        }

        item = default;
        return false;
    }

    /// <summary>
    /// Lists every held or worn item that passes the whitelist, with worn items checked two levels deep.
    /// </summary>
    public void GetCarried(Entity<MobItemUseComponent> ent, MobItemQuery query, List<EntityUid> items)
    {
        foreach (var held in _hands.EnumerateHeld(ent.Owner))
        {
            if (IsCandidate(ent.AsNullable(), query, held))
                items.Add(held);
        }

        if (!_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var slots))
            return;

        while (slots.MoveNext(out var slot))
        {
            foreach (var worn in slot.ContainedEntities)
            {
                AddInside(ent, query, worn, SearchDepth, items);
            }
        }
    }

    /// <summary>Adds the entity if it passes, else looks through its containers down to the given depth.</summary>
    private void AddInside(Entity<MobItemUseComponent> ent, MobItemQuery query, EntityUid uid, int depth,
        List<EntityUid> items)
    {
        if (IsCandidate(ent.AsNullable(), query, uid))
        {
            items.Add(uid);
            return;
        }

        if (depth <= 0 || !TryComp<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var child in container.ContainedEntities)
            {
                AddInside(ent, query, child, depth - 1, items);
            }
        }
    }

    /// <summary>
    /// Checks the entity, then its containers down to the given depth. A gun's own slots are never searched, so a
    /// reload never strips the magazine, chamber or cell out of a holstered backup gun.
    /// </summary>
    private bool TryFindInside(Entity<MobItemUseComponent?> ent, MobItemQuery query, EntityUid uid, int depth, out EntityUid item)
    {
        item = uid;
        if (IsCandidate(ent, query, uid))
            return true;

        if (depth <= 0 || HasComp<GunComponent>(uid) || !TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var child in container.ContainedEntities)
            {
                if (TryFindInside(ent, query, child, depth - 1, out item))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether the mob may treat its own wounds now: it treats in a fight and its treat gap has passed.</summary>
    public bool MayTreat(EntityUid uid)
    {
        return TryComp<MobItemUseComponent>(uid, out var comp) && comp.Treats && _timing.CurTime >= comp.NextTreat;
    }

    /// <summary>Whether the mob may treat its own wounds out of a fight now: it does so and its calm gap has passed.</summary>
    public bool MayTreatCalm(EntityUid uid)
    {
        return TryComp<MobItemUseComponent>(uid, out var comp) && comp.TreatsCalm && _timing.CurTime >= comp.NextCalmTreat;
    }

    /// <summary>How the body stands now, for judging a treatment with <see cref="Better"/>.</summary>
    public MobTreatProgress Progress(EntityUid body)
    {
        var damage = CompOrNull<DamageableComponent>(body)?.TotalDamage.Float() ?? 0f;
        var blood = TryComp<BloodstreamComponent>(body, out var stream)
            ? _bloodstream.GetBloodLevelPercentage(body, stream)
            : 0f;
        return new MobTreatProgress(damage, blood, _life.GetBleedRate(body), _timing.CurTime);
    }

    /// <summary>Whether the body is better than at <paramref name="before"/>: less damage, more blood or slower bleeding.</summary>
    public bool Better(EntityUid body, MobTreatProgress before)
    {
        var now = Progress(body);
        return now.Damage < before.Damage - 0.5f
            || now.Blood > before.Blood + 0.005f
            || now.Bleed < before.Bleed - 0.01f;
    }

    /// <summary>Starts the mob's treat gap after it treated its own wounds, or its calm gap for a calm treatment.</summary>
    public void Treated(EntityUid uid, bool calm = false)
    {
        if (!TryComp<MobItemUseComponent>(uid, out var comp))
            return;

        if (calm)
            comp.NextCalmTreat = _timing.CurTime + comp.CalmTreatGap;
        else
            comp.NextTreat = _timing.CurTime + comp.TreatGap;
    }

    /// <summary>
    /// The conjure cheat (<see cref="MobItemUseComponent.ConjureTreatment"/>): treats the mob's wounds with the first
    /// conjured medicine that helps, and starts its calm gap. False when none helped.
    /// </summary>
    public bool ConjureTreatment(EntityUid uid)
    {
        Treated(uid, calm: true);
        var before = CompOrNull<DamageableComponent>(uid)?.TotalDamage;
        var helped = Conjure(uid, true, out var tiedOff);
        // A tourniquet never moves the damage total, so it says nothing about the next treatment.
        if (TryComp<MobItemUseComponent>(uid, out var comp))
        {
            comp.FutileDamage = helped && !tiedOff && CompOrNull<DamageableComponent>(uid)?.TotalDamage == before
                ? before
                : null;
        }

        return helped;
    }

    /// <summary>Whether a conjured medicine would help the mob now. Changes nothing, so planning may call it.</summary>
    public bool CanConjureTreat(EntityUid uid)
    {
        return Conjure(uid, false, out _);
    }

    private bool Conjure(EntityUid uid, bool apply, out bool tiedOff)
    {
        tiedOff = false;
        if (!TryComp<MobItemUseComponent>(uid, out var comp) || !TryComp<DamageableComponent>(uid, out var damageable)
            || !apply && comp.FutileDamage == damageable.TotalDamage)
            return false;

        if (comp.ConjureTourniquet)
        {
            foreach (var (part, _) in _body.WgSeverable(uid))
            {
                if (_bleeding.HasUndressableBleed(part) && !_bleeding.IsTiedOff(part)
                    && (!apply || _tourniquets.Apply(uid, part)))
                {
                    tiedOff = apply;
                    return true;
                }
            }
        }

        foreach (var id in comp.ConjureTreatment)
        {
            if (!_conjured.TryGetValue(id, out var supply) || TerminatingOrDeleted(supply))
            {
                // Planning spawns nothing: a medicine not made yet counts as helping, and the treatment makes it.
                if (!apply)
                    return true;

                _conjured[id] = supply = Spawn(id, MapCoordinates.Nullspace);
            }

            if (!TryComp<HealingComponent>(supply, out var healing) || !_healing.IsWoundDamaged((uid, damageable), healing, null))
                continue;

            if (apply)
                _woundHealing.TryApplyHealing(uid, null, (supply, healing), uid, out _, out _);
            return true;
        }

        return false;
    }

    /// <summary>Makes the mob skip the item for its reject time.</summary>
    public void Reject(EntityUid uid, EntityUid item, TimeSpan? time = null)
    {
        if (TryComp<MobItemUseComponent>(uid, out var comp))
            _errands.Reject(uid, item, time ?? comp.RejectTime);
    }

    /// <summary>Whether the item sits in a gun's own slot, such as a magazine loaded in it.</summary>
    public bool InGun(EntityUid item)
    {
        return _container.TryGetContainingContainer((item, null, null), out var container)
               && HasComp<GunComponent>(container.Owner);
    }

    /// <summary>True when the item's outermost container belongs to the mob.</summary>
    public bool IsCarried(EntityUid uid, EntityUid item)
    {
        return TryGetOuter(item, out var container)
            && container.Owner == uid;
    }

    /// <summary>
    /// True when the item passes the whitelist and the mob isn't leaving it alone, and with <see cref="MobItemQuery.CheckUse"/>, is
    /// strong enough and no handler cancels it.
    /// </summary>
    private bool IsCandidate(Entity<MobItemUseComponent?> ent, MobItemQuery query, EntityUid item)
    {
        if (_errands.Rejected(ent, item) || !_whitelist.IsWhitelistPass(query.Whitelist, item) || InGun(item)
            || query.Fits is { } fits && !fits(item))
            return false;

        if (!query.CheckUse)
            return true;

        if (query.MinMeleeDamage > 0f
            && TryComp<MeleeWeaponComponent>(item, out var melee)
            && (HasComp<GunComponent>(item) || melee.Damage.GetTotal().Float() < query.MinMeleeDamage))
            return false;

        var ev = new MobItemCandidateEvent(ent.Owner, query);
        RaiseLocalEvent(item, ref ev);
        return !ev.Cancelled;
    }

    public void NoteSeek(EntityUid uid, EntityUid item)
    {
        if (!TryComp<MobItemUseComponent>(uid, out var comp) || IsCarried(uid, item))
            return;

        if (comp.Seeking != item)
        {
            comp.Seeking = item;
            comp.SeekCount = 0;
        }

        if (++comp.SeekCount < comp.SeekTries)
            return;

        RejectUnreachable(uid, item);
    }

    /// <summary>
    /// Whether the mob finds a path to the item. One with no way to it is skipped for a while, but not one asked about
    /// before the navmesh under either end was built: the next plan asks again.
    /// </summary>
    public async Task<bool> CanReach(EntityUid uid, EntityUid item, PathFlags flags, CancellationToken cancelToken)
    {
        if (IsCarried(uid, item) || !TryComp<MobItemUseComponent>(uid, out var comp))
            return true;

        var now = _timing.CurTime;
        var xform = Transform(uid);
        var spot = TakeSpot(item);
        if (comp.Reached == item && now < comp.ReachedUntil
            || _ai.CanMoveInSpace(uid) && spot.EntityId != xform.GridUid)
            return true;

        // Read before the path is asked for: the navmesh may be built by the time the answer is in.
        var unbuilt = _pathfinding.WgAwaitsNavmesh(xform.Coordinates) || _pathfinding.WgAwaitsNavmesh(spot);
        _ai.Tally(NumobStat.Paths);
        var path = await _pathfinding.GetPath(uid, xform.Coordinates, spot, comp.ReachRange, cancelToken, flags);
        if (cancelToken.IsCancellationRequested || !Exists(uid) || !Exists(item))
            return false;

        if (path.Result != PathResult.Path)
        {
            if (!unbuilt)
                RejectUnreachable(uid, item);
            return false;
        }

        comp.Reached = item;
        comp.ReachedUntil = now + comp.ReachCheckTime;
        return true;
    }

    /// <summary>Notes that the mob's search for treatment for itself found nothing or failed.</summary>
    public void SelfCareFailed(EntityUid uid)
    {
        if (TryComp<MobItemUseComponent>(uid, out var comp))
            comp.SelfCareFailedUntil = _timing.CurTime + comp.SelfCareFailTime;
    }

    /// <summary>Whether the mob can't treat itself right now, so an ally may treat it while it is still up.</summary>
    public bool SelfCareFailing(EntityUid uid)
    {
        return TryComp<MobItemUseComponent>(uid, out var comp) && _timing.CurTime < comp.SelfCareFailedUntil;
    }

    public void RejectUnreachable(EntityUid uid, EntityUid item)
    {
        if (!TryComp<MobItemUseComponent>(uid, out var comp))
            return;

        if (comp.Seeking == item)
            comp.Seeking = null;

        Reject(uid, TryGetSupplyPoint(item, out var point) ? point : item, comp.SeekRejectTime);
    }

    /// <summary>Leaves the rest of a shared stack for other mobs.</summary>
    public EntityUid TakeOneOf(EntityUid uid, EntityUid item)
    {
        if (IsCarried(uid, item) || !TryComp<StackComponent>(item, out var stack) || stack.Count <= 1)
            return item;

        return _stack.Split(item, 1, Transform(uid).Coordinates, stack) ?? item;
    }

    /// <summary>Clears the retry count once a mob reaches its item.</summary>
    public void ClearSeek(EntityUid uid, EntityUid item)
    {
        if (!TryComp<MobItemUseComponent>(uid, out var comp) || comp.Seeking != item)
            return;

        comp.Seeking = null;
        comp.SeekCount = 0;
    }
}

/// <summary>What an item search looks for and where.</summary>
/// <param name="MinMeleeDamage">Above zero, skips any gun and any melee weapon with less total damage.</param>
/// <param name="CheckUse">Skips items that would not do for their use, such as an empty hypospray or a weak weapon.</param>
/// <param name="MinRounds">Skips any magazine or ammo box holding this many rounds or fewer.</param>
/// <param name="BleedOnly">Skips any healing item that does not stop bleeding.</param>
/// <param name="Range">
/// How far the floor search goes, with no line of sight needed. Zero or less covers the mob's home.
/// </param>
/// <param name="NotFor">
/// Set when looking for an ammo box: skips any that passes this whitelist, such as the gun's own magazines.
/// </param>
/// <param name="AmmoFor">Set when looking for an ammo box: skips any whose rounds don't fit this magazine whitelist.</param>
/// <param name="Need">Set by a need search (<see cref="MobNeedSystem"/>), so handlers check the item will do its job.</param>
/// <param name="Fits">Set by a need search: false skips the item, such as a tool without the quality the target needs.</param>
public readonly record struct MobItemQuery(
    EntityWhitelist Whitelist,
    MobItemSources Sources = MobItemSources.All,
    float MinMeleeDamage = 0f,
    bool CheckUse = true,
    int MinRounds = 0,
    EntityWhitelist? AmmoFor = null,
    EntityUid? Patient = null,
    bool BleedOnly = false,
    float? Range = null,
    EntityWhitelist? NotFor = null,
    ProtoId<MobNeedPrototype>? Need = null,
    Func<EntityUid, bool>? Fits = null);

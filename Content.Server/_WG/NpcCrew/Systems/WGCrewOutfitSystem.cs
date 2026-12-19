using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server._WG.ShipCommand;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Buckle.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Roster crewmen's clothes: a ship's company is dressed with some variety when the roster staffs it
/// (<see cref="WGCrewWardrobePrototype"/>), what each then wears is remembered (<see cref="WGCrewOutfitComponent"/>),
/// and a crewman stripped of any of it fetches it back and puts it on again once it is up and free.
/// <see cref="HTN.WGCrewFindKitOperator"/> picks the piece and <see cref="HTN.WGCrewWearOperator"/> puts it on.
/// </summary>
public sealed partial class WGCrewOutfitSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WGCrewEvaSystem _eva = default!;
    [Dependency] private MobErrandSystem _errands = default!;

    /// <summary>The order pieces go back on: what others hang from first.</summary>
    private static readonly string[] Order =
    {
        "jumpsuit", "shoes", "outerClothing", "suitstorage", "gloves", "mask", "head", "eyes", "ears", "neck",
        "back", "belt", "id", "pocket1", "pocket2",
    };

    /// <summary>How far, in metres, it goes for a piece.</summary>
    private const float Range = 40f;

    private const float Reach = 1.5f;
    /// <summary>How long a piece that would not go on is left.</summary>
    private static readonly TimeSpan SkipTime = TimeSpan.FromMinutes(3);

    /// <summary>How long a piece it set out for and did not get is left.</summary>
    private static readonly TimeSpan GiveUpTime = TimeSpan.FromSeconds(60);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipPostStaffedEvent>(OnStaffed);
    }

    /// <summary>Dresses a newly staffed crewman from its role's wardrobes, then remembers what it wears.</summary>
    private void OnStaffed(ref WGShipPostStaffedEvent ev)
    {
        if (!TryComp<WGCrewComponent>(ev.Mob, out var crew))
            return;
        Dress(ev.Mob, crew);
        Remember(ev.Mob);
    }

    /// <summary>Swaps pieces of its loadout for others its role's wardrobes allow, each slot by its chance.</summary>
    public void Dress(EntityUid mob, WGCrewComponent crew)
    {
        if (crew.Role is not { } role)
            return;
        var coordinates = Transform(mob).Coordinates;
        foreach (var wardrobe in _prototypes.EnumeratePrototypes<WGCrewWardrobePrototype>())
        {
            if (!wardrobe.Roles.Contains(role))
                continue;
            foreach (var (slot, choices) in wardrobe.Slots)
            {
                if (choices.Items.Count == 0 || !_random.Prob(choices.Chance) || !_inventory.HasSlot(mob, slot))
                    continue;
                if (_inventory.TryGetSlotEntity(mob, slot, out var old))
                {
                    // A suit's own helmet or a piece that won't come off stays. It is lifted straight out of its slot:
                    // unequipping a jumpsuit drops the ID and what is in the pockets, a connected air tank among it.
                    if (HasComp<AttachedClothingComponent>(old)
                        || !_inventory.TryGetSlotContainer(mob, slot, out var worn, out _)
                        || !_containers.Remove(old.Value, worn, force: true))
                        continue;
                }
                var item = SpawnAttachedTo(_random.Pick(choices.Items), coordinates);
                if (_inventory.TryEquip(mob, item, slot, silent: true, force: true))
                {
                    QueueDel(old);
                    continue;
                }

                QueueDel(item);
                if (old is { } kept)
                    _inventory.TryEquip(mob, kept, slot, silent: true, force: true);
            }
        }
    }

    /// <summary>Records what it wears now as its own.</summary>
    public void Remember(EntityUid mob)
    {
        var outfit = EnsureComp<WGCrewOutfitComponent>(mob);
        outfit.Worn.Clear();
        foreach (var slot in Order)
        {
            // A suit's helmet comes back with the suit, not by itself.
            if (_inventory.TryGetSlotEntity(mob, slot, out var item) && !HasComp<AttachedClothingComponent>(item))
                outfit.Worn[slot] = item.Value;
        }
    }

    /// <summary>
    /// The next missing piece it can get, the slot it goes in and where it lies, if it is free to go for it; false
    /// when it lacks nothing it can get.
    /// </summary>
    public bool TryFindPiece(EntityUid mob, out EntityUid piece, out string slot, out EntityCoordinates coordinates)
    {
        piece = default;
        slot = string.Empty;
        coordinates = default;
        if (!TryComp<WGCrewOutfitComponent>(mob, out var outfit) || !Free(mob))
            return false;

        foreach (var candidate in Order)
        {
            if (!Missing(mob, outfit, candidate, out piece))
                continue;
            slot = candidate;
            coordinates = Transform(Holder(piece) ?? piece).Coordinates;
            return true;
        }
        return false;
    }

    /// <summary>
    /// At the piece: takes it from where it lies and puts it on. False when it is not near it or it won't go on, and
    /// then it is left a while.
    /// </summary>
    public bool Wear(EntityUid mob, EntityUid piece, string slot)
    {
        if (!TryComp<WGCrewOutfitComponent>(mob, out var outfit) || !Free(mob)
            || !Missing(mob, outfit, slot, out var current) || current != piece
            || !_interaction.InRangeUnobstructed(mob, Holder(piece) ?? piece, Reach))
            return false;

        if (_containers.IsEntityInContainer(piece))
            _containers.TryRemoveFromContainer(piece, true);
        if (!_inventory.TryEquip(mob, piece, slot, silent: true, force: true))
        {
            _errands.Reject(mob, piece, SkipTime);
            return false;
        }

        if (slot == "outerClothing")
            _eva.FitSuitHelmet(mob);
        return true;
    }

    /// <summary>Whether it wears the piece now.</summary>
    public bool Wears(EntityUid mob, EntityUid piece, string slot)
    {
        return _inventory.TryGetSlotEntity(mob, slot, out var worn) && worn == piece;
    }

    /// <summary>Leaves a piece it could not get to alone for a while.</summary>
    public void GiveUp(EntityUid mob, EntityUid piece)
    {
        if (!_errands.RejectedFor(mob, piece))
            _errands.Reject(mob, piece, GiveUpTime);
    }

    /// <summary>
    /// Whether a slot of its lacks its piece and the piece can be had: it still exists, the slot is empty, and it lies
    /// loose on its ship within range, or in a container no person holds (an autodoc's tray, a crate).
    /// </summary>
    private bool Missing(EntityUid mob, WGCrewOutfitComponent outfit, string slot, out EntityUid piece)
    {
        piece = default;
        if (!outfit.Worn.TryGetValue(slot, out piece) || TerminatingOrDeleted(piece) || !_errands.Free(mob, piece)
            || _inventory.TryGetSlotEntity(mob, slot, out _))
            return false;

        var grid = Transform(mob).GridUid;
        var spot = Holder(piece) ?? piece;
        var xform = Transform(spot);
        if (grid == null || xform.GridUid != grid
            || (_transform.GetWorldPosition(xform) - _transform.GetWorldPosition(mob)).LengthSquared() > Range * Range)
            return false;

        if (!_containers.TryGetContainingContainer(piece, out var container))
            return xform.ParentUid == grid && !xform.Anchored;
        // Never off a person, out of something a person carries, or out of anything locked or welded shut.
        var holder = container.Owner;
        if (TryComp<Content.Shared.Lock.LockComponent>(holder, out var locked) && locked.Locked
            || TryComp<Content.Shared.Tools.Components.WeldableComponent>(holder, out var weld) && weld.IsWelded)
            return false;
        return !HasComp<MobStateComponent>(holder) && Transform(holder).ParentUid == grid;
    }

    /// <summary>The thing a piece lies in, if any.</summary>
    private EntityUid? Holder(EntityUid piece)
    {
        return _containers.TryGetContainingContainer(piece, out var container) ? container.Owner : null;
    }

    /// <summary>Up, itself, not fighting, not in a bed or a medic's hands, not on a break or a job.</summary>
    private bool Free(EntityUid mob)
    {
        return _mobs.IsAlive(mob) && !HasComp<ActorComponent>(mob) && !_weapons.HasLiveThreat(mob)
            && CompOrNull<BuckleComponent>(mob)?.BuckledTo == null
            && !EntityManager.System<WGCrewMedicSystem>().IsDown(mob)
            && !EntityManager.System<WGCrewMedicSystem>().UnderCare(mob)
            && !EntityManager.System<WGCrewDowntimeSystem>().OnBreak(mob)
            && !EntityManager.System<WGCrewWorkSystem>().HasJob(mob);
    }
}

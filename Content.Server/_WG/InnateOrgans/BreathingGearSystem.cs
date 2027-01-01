using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// Starts nitrogen and plasma breathers with a double emergency tank of their gas at hand, and already breathing from it
/// where they can't breathe the air. The one in their survival box is used first.
/// </summary>
public sealed partial class BreathingGearSystem : EntitySystem
{
    [Dependency] private GasTankSystem _tanks = default!;
    [Dependency] private InnateOrganSystem _organs = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string MaskSlot = "mask";
    private static readonly EntProtoId Mask = "ClothingMaskBreath";

    /// <summary>Where a tank can be breathed from, best first.</summary>
    private static readonly string[] TankSlots = { "pocket1", "pocket2", "suitstorage", "belt" };

    private static readonly Dictionary<WGBreath, EntProtoId> Tanks = new()
    {
        [WGBreath.Nitrogen] = "DoubleEmergencyNitrogenTankFilled",
        [WGBreath.Plasma] = "WGDoubleEmergencyPlasmaTankFilled",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RespiratorComponent, StartingGearEquippedEvent>(OnStartingGear, before: new[] { typeof(InternalsSystem) });
    }

    private void OnStartingGear(Entity<RespiratorComponent> ent, ref StartingGearEquippedEvent args)
    {
        if (!TryComp<InternalsComponent>(ent, out var internals)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || !_proto.TryIndex(humanoid.Species, out var species)
            || WGBiotypeRules.Resolve(humanoid.Biotype, species) != WGBiotype.Organic
            || InnateOrganRules.Breathes(humanoid.Species, _organs.GetPicks(ent) ?? new List<WGOrganPick>(), _proto) is not { } gas
            || !Tanks.TryGetValue(gas, out var id))
            return;

        var tank = FindCarried(ent, id) ?? SpawnAtPosition(id, Transform(ent).Coordinates);
        PutAtHand(ent, tank);

        if (internals.GasTankEntity != null || _respirator.CanMetabolizeInhaledAir(ent.Owner))
            return;

        if (internals.BreathTools.Count == 0)
            WearMask(ent);

        if (TryComp<GasTankComponent>(tank, out var air))
            _tanks.ConnectToInternals((tank, air), ent);
    }

    /// <summary>Finds an item of a prototype on a body, however deep in its bags.</summary>
    private EntityUid? FindCarried(EntityUid uid, EntProtoId id)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
        {
            if (Find(item) is { } found)
                return found;
        }

        return null;

        EntityUid? Find(EntityUid item)
        {
            if (Prototype(item)?.ID == id.Id)
                return item;

            if (!TryComp<StorageComponent>(item, out var storage))
                return null;

            foreach (var inside in storage.Container.ContainedEntities)
            {
                if (Find(inside) is { } found)
                    return found;
            }

            return null;
        }
    }

    /// <summary>Moves a tank to a pocket, the suit, the belt or a hand, unless it is in one already.</summary>
    private void PutAtHand(EntityUid uid, EntityUid tank)
    {
        if (_containers.TryGetContainingContainer((tank, null, null), out var container) && container.Owner == uid)
            return;

        _transform.SetCoordinates(tank, Transform(uid).Coordinates);
        foreach (var slot in TankSlots)
        {
            if (!_inventory.TryGetSlotEntity(uid, slot, out _) && _inventory.TryEquip(uid, tank, slot, silent: true))
                return;
        }

        if (!_hands.TryPickupAnyHand(uid, tank, checkActionBlocker: false))
            Stow(uid, tank);
    }

    /// <summary>Puts on a breath mask, in place of a mask that can't be breathed through.</summary>
    private void WearMask(EntityUid uid)
    {
        if (_inventory.TryGetSlotEntity(uid, MaskSlot, out var worn) && _inventory.TryUnequip(uid, MaskSlot, silent: true))
            Stow(uid, worn.Value);

        var mask = SpawnAtPosition(Mask, Transform(uid).Coordinates);
        if (!_inventory.TryEquip(uid, mask, MaskSlot, silent: true))
            Stow(uid, mask);
    }

    private void Stow(EntityUid uid, EntityUid item)
    {
        if (!_inventory.TryGetSlotEntity(uid, "back", out var bag) || !_storage.Insert(bag.Value, item, out _, playSound: false))
            _hands.TryPickupAnyHand(uid, item, checkActionBlocker: false);
    }
}

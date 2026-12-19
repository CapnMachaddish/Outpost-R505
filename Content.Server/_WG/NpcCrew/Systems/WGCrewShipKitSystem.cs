using Content.Server._WG.NpcCrew.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Atmos.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Dresses a ship crewman in its profile's ship kit (<see cref="WGCrewShipKitPrototype"/>) after its loadout: belt,
/// bag on the back, full jetpack in suit storage, air tank in a pocket. Only empty slots are filled; a weapon on its
/// back goes to its hands so the bag can go on, and nothing it wears is deleted.
/// </summary>
public sealed partial class WGCrewShipKitSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    /// <summary>The kit of a crewman whose profile names none, or who has no profile.</summary>
    private static readonly ProtoId<WGCrewShipKitPrototype> DefaultKit = "WGCrewShipKitDefault";

    private static readonly string[] Pockets = { "pocket1", "pocket2" };

    /// <summary>Whether a crewman posted here serves on a ship: a grid in space, not a planet's own ground.</summary>
    public bool OnShip(EntityCoordinates post)
    {
        return post.EntityId is { Valid: true } grid && HasComp<MapGridComponent>(grid)
               && Transform(grid).MapUid is { } map && map != grid && !HasComp<MapGridComponent>(map);
    }

    /// <summary>Puts the ship kit of the crewman's profile on it.</summary>
    public void Dress(EntityUid mob, ProtoId<WGCrewProfilePrototype>? profile)
    {
        var id = profile is { } named && _prototypes.TryIndex(named, out var proto) && proto.ShipKit is { } own
            ? own
            : DefaultKit;
        if (!_prototypes.TryIndex(id, out var kit))
            return;

        var coordinates = Transform(mob).Coordinates;
        // A weapon slung on the back is carried in hand, so the back takes a bag.
        if (_inventory.TryGetSlotEntity(mob, "back", out var back) && !HasComp<StorageComponent>(back)
            && !HasComp<JetpackComponent>(back) && !HasComp<GasTankComponent>(back)
            && _hands.TryGetEmptyHand(mob, out _) && _inventory.TryUnequip(mob, "back", silent: true, force: true))
            _hands.TryPickupAnyHand(mob, back.Value, checkActionBlocker: false);

        Fill(mob, "back", kit.Bag, coordinates);
        Fill(mob, "belt", kit.Belt, coordinates);

        // A tank its loadout put in suit storage moves to a free pocket, as the jetpack goes there.
        if (kit.Jetpack != null && _inventory.TryGetSlotEntity(mob, "suitstorage", out var stored) && IsAirTank(stored.Value)
            && FreePocket(mob) is { } pocket && _inventory.TryUnequip(mob, "suitstorage", silent: true, force: true)
            && !_inventory.TryEquip(mob, stored.Value, pocket, silent: true, force: true))
            _inventory.TryEquip(mob, stored.Value, "suitstorage", silent: true, force: true);
        // Its air is read from the first pocket (MobEva.tankSlot): a tank in the second moves over.
        if (_inventory.TryGetSlotEntity(mob, "pocket2", out var second) && IsAirTank(second.Value)
            && !_inventory.TryGetSlotEntity(mob, "pocket1", out _)
            && _inventory.TryUnequip(mob, "pocket2", silent: true, force: true))
            _inventory.TryEquip(mob, second.Value, "pocket1", silent: true, force: true);
        // A tank its loadout gave it that no pocket takes, such as a full-size one, rides in its bag as a spare.
        if (kit.Jetpack != null && _inventory.TryGetSlotEntity(mob, "suitstorage", out var big) && IsAirTank(big.Value)
            && _inventory.TryUnequip(mob, "suitstorage", silent: true, force: true) && !Bag(mob, big.Value))
            QueueDel(big.Value);
        // Anything else there, such as a pistol, goes to a free hand or its bag.
        if (kit.Jetpack != null && !HasJetpack(mob) && _inventory.TryGetSlotEntity(mob, "suitstorage", out var other)
            && _inventory.TryUnequip(mob, "suitstorage", silent: true, force: true)
            && !(_hands.TryGetEmptyHand(mob, out _) && _hands.TryPickupAnyHand(mob, other.Value, checkActionBlocker: false))
            && !Bag(mob, other.Value))
            _inventory.TryEquip(mob, other.Value, "suitstorage", silent: true, force: true);
        if (!HasJetpack(mob))
            Fill(mob, "suitstorage", kit.Jetpack, coordinates);

        if (kit.Tank is { } tank && !HasPocketTank(mob))
        {
            FreeSlot(mob, "pocket1");
            if (!_inventory.TryGetSlotEntity(mob, "pocket1", out _))
                Fill(mob, "pocket1", tank, coordinates);
            else
                Stow(mob, tank, coordinates);
        }
    }

    /// <summary>
    /// Empties a pocket for its air tank without losing what it held: into the other pocket when free; a weapon there
    /// swaps places with what the other pocket holds, which goes in its bag; anything else goes in its bag.
    /// </summary>
    public void FreeSlot(EntityUid mob, string slot)
    {
        if (!_inventory.TryGetSlotEntity(mob, slot, out var held) || IsAirTank(held.Value))
            return;

        var other = slot == "pocket1" ? "pocket2" : slot == "pocket2" ? "pocket1" : null;
        if (other != null && _inventory.TryGetSlotEntity(mob, other, out var neighbour) && IsWeapon(held.Value)
            && !IsWeapon(neighbour.Value) && _inventory.TryUnequip(mob, other, silent: true, force: true)
            && !Bag(mob, neighbour.Value))
            _inventory.TryEquip(mob, neighbour.Value, other, silent: true, force: true);

        if (!_inventory.TryUnequip(mob, slot, silent: true, force: true))
            return;
        if (other != null && _inventory.TryEquip(mob, held.Value, other, silent: true, force: true) || Bag(mob, held.Value))
            return;

        _inventory.TryEquip(mob, held.Value, slot, silent: true, force: true);
    }

    /// <summary>Puts an item in the bag on its back. False when there is no bag or no room.</summary>
    private bool Bag(EntityUid mob, EntityUid item)
    {
        return _inventory.TryGetSlotEntity(mob, "back", out var bag) && TryComp<StorageComponent>(bag, out var storage)
               && _storage.Insert(bag.Value, item, out _, storageComp: storage, playSound: false);
    }

    private bool IsWeapon(EntityUid item)
    {
        return HasComp<GunComponent>(item) || HasComp<MeleeWeaponComponent>(item);
    }

    private void Fill(EntityUid mob, string slot, EntProtoId? proto, EntityCoordinates coordinates)
    {
        if (proto is not { } id || _inventory.TryGetSlotEntity(mob, slot, out _))
            return;

        var item = SpawnAttachedTo(id, coordinates);
        if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
            QueueDel(item);
    }

    /// <summary>Puts a spawned item in the bag on its back, or deletes it when there is no room.</summary>
    private void Stow(EntityUid mob, EntProtoId proto, EntityCoordinates coordinates)
    {
        var item = SpawnAttachedTo(proto, coordinates);
        if (!Bag(mob, item))
            QueueDel(item);
    }

    private string? FreePocket(EntityUid mob)
    {
        foreach (var pocket in Pockets)
        {
            if (!_inventory.TryGetSlotEntity(mob, pocket, out _))
                return pocket;
        }

        return null;
    }

    private bool HasPocketTank(EntityUid mob)
    {
        return _inventory.TryGetSlotEntity(mob, "pocket1", out var item) && IsAirTank(item.Value);
    }

    private bool IsAirTank(EntityUid item)
    {
        return HasComp<GasTankComponent>(item) && !HasComp<JetpackComponent>(item);
    }

    private bool HasJetpack(EntityUid mob)
    {
        return _inventory.TryGetSlotEntity(mob, "suitstorage", out var stored) && HasComp<JetpackComponent>(stored)
               || _inventory.TryGetSlotEntity(mob, "back", out var back) && HasComp<JetpackComponent>(back);
    }
}

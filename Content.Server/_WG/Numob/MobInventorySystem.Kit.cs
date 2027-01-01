using Content.Shared.Clothing.Components;
using Robust.Shared.Random;
using System.Linq;
using Content.Server.Spawners.Components;
using Content.Server.Storage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

public sealed partial class MobInventorySystem
{
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<MobWeaponKitPrototype>())
            LoadKits();
    }

    /// <summary>Indexes kits by marker glove and mob prototype, skipping kits that name missing prototypes.</summary>
    private void LoadKits()
    {
        _kits.Clear();
        _mobKits.Clear();
        foreach (var kit in _proto.EnumeratePrototypes<MobWeaponKitPrototype>())
        {
            if (Missing(kit.Weapon) || Missing(kit.Offhand) || Missing(kit.Ammo) || Missing(kit.Sidearm))
            {
                Log.Error($"Mob weapon kit {kit.ID} names an entity prototype that does not exist.");
                continue;
            }

            if (kit.Glove is { } glove)
                _kits[glove] = kit;

            foreach (var mob in kit.Mobs)
            {
                _mobKits[mob] = kit;
            }
        }
    }

    private bool Missing(EntProtoId? id)
    {
        return id != null && !_proto.HasIndex(id.Value);
    }

    private void OnMapInit(Entity<MobInventoryComponent> ent, ref MapInitEvent args)
    {
        _pending.Add(ent);
    }

    /// <summary>Gives a mob its gun, ammo, offhand, sidearm and bagged loot from its kit or loot bundles.</summary>
    private void Equip(Entity<MobInventoryComponent> ent)
    {
        EntityUid? glove = null;
        MobWeaponKitPrototype? kit = null;
        foreach (var slot in ent.Comp.MarkerSlots)
        {
            if (_inventory.TryGetSlotEntity(ent, slot, out var worn)
                && MetaData(worn.Value).EntityPrototype is { } wornProto
                && _kits.TryGetValue(wornProto.ID, out kit))
            {
                glove = worn;
                break;
            }
        }

        if (kit == null && MetaData(ent).EntityPrototype is { } own)
            _mobKits.TryGetValue(own.ID, out kit);

        var coordinates = Transform(ent).Coordinates;
        RollLoot(ent);

        EntityUid? weapon = null;
        EntProtoId? ammo = null;
        var spares = 0;
        if (TryPickLootGun(ent, out var lootGun, out var caseAmmo, out var rolledIn, out var rolledAt))
        {
            var gun = SpawnAttachedTo(lootGun, coordinates);
            if (TryGetLootAmmo(ent, gun, lootGun, caseAmmo, kit, out ammo, out spares))
            {
                weapon = gun;
                rolledIn?.RemoveAt(rolledAt);
            }
            else
            {
                Del(gun);
                if (kit?.Weapon != null)
                    rolledIn?.RemoveAt(rolledAt);
            }
        }

        if (weapon == null)
        {
            if (kit == null)
            {
                _loot.Clear();
                // A mob that comes with its own weapons still gets its supplies, in the storage it wears.
                _bags.Clear();
                AddWornBags(ent);
                GiveSupplies(ent, coordinates);
                return;
            }

            if (kit.Weapon is { } weaponProto)
            {
                weapon = SpawnAttachedTo(weaponProto, coordinates);
                RemoveRolled(weaponProto);
            }

            ammo = kit.Ammo;
            spares = kit.Spares;
        }

        ent.Comp.Kit = kit?.ID;
        ent.Comp.Armed = true;
        var hands = EnsureComp<HandsComponent>(ent);
        if (hands.Count == 0)
        {
            _hands.AddHand(ent, "hand_right", HandLocation.Right, hands);
            _hands.AddHand(ent, "hand_left", HandLocation.Left, hands);
        }

        if (glove != null && kit is { KeepMarker: false })
            Del(glove);

        RemoveBuiltIn(ent);

        if (weapon != null)
        {
            ent.Comp.Gunner = HasComp<GunComponent>(weapon);
            if (ammo is { } loaded && TryGetSlot(weapon.Value, MagazineSlot, out var slot) && !slot.HasItem)
                _slots.TryInsert(weapon.Value, slot, SpawnAttachedTo(loaded, coordinates), null);

            else if (ammo is { } bolt && TryGetContainerSlot(weapon.Value, out var boltSlot) && !boltSlot.HasItem)
                _slots.TryInsert(weapon.Value, boltSlot, SpawnAttachedTo(bolt, coordinates), null);

            _hands.TryPickupAnyHand(ent, weapon.Value, false, animate: false, handsComp: hands);
        }

        if (kit?.Offhand is { } offhand)
        {
            RemoveRolled(offhand);
            _hands.TryPickupAnyHand(ent, SpawnAttachedTo(offhand, coordinates), false, animate: false, handsComp: hands);
        }

        StowLoot(ent, coordinates);

        if (ammo is { } spareProto)
        {
            for (var i = 0; i < spares; i++)
            {
                var spare = SpawnAttachedTo(spareProto, coordinates);
                if (i < ent.Comp.SpareSlots.Count && _inventory.TryEquip(ent, spare, ent.Comp.SpareSlots[i], true, true))
                    continue;

                if (!TryStow(spare, _bags.Count - 1))
                    Del(spare);
            }
        }

        if (kit?.Sidearm is { } sidearmProto)
        {
            var sidearm = SpawnAttachedTo(sidearmProto, coordinates);
            if (!TryStow(sidearm, _bags.Count - 1))
                Del(sidearm);
        }

        GiveSupplies(ent, coordinates);

        CollectInhand(ent, coordinates);

        if (weapon == null)
            return;

        if (HasComp<WieldableComponent>(weapon))
        {
            foreach (var held in _hands.EnumerateHeld(ent.Owner).ToArray())
            {
                if (held != weapon
                    && _hands.TryDrop(ent.Owner, held, checkActionBlocker: false)
                    && !TryStow(held, _bags.Count - 1))
                    _hands.TryPickupAnyHand(ent, held, false, animate: false, handsComp: hands);
            }
        }

        Ready(ent, weapon.Value);
    }

    /// <summary>Removes the mob's built-in gun, which the held weapon replaces.</summary>
    public void RemoveBuiltIn(Entity<MobInventoryComponent> ent)
    {
        foreach (var name in ent.Comp.Remove)
        {
            if (_factory.TryGetRegistration(name, out var registration))
                RemComp(ent, registration.Type);
        }
    }

    /// <summary>Gives a kit mob its built-in gun back from its prototype and puts the kit gun away.</summary>
    public void RestoreBuiltIn(Entity<MobInventoryComponent> ent)
    {
        if (!ent.Comp.Armed || !ent.Comp.Gunner || MetaData(ent).EntityPrototype is not { } prototype)
            return;

        var registry = new ComponentRegistry();
        foreach (var name in ent.Comp.Remove)
        {
            if (prototype.Components.TryGetValue(name, out var entry))
                registry[name] = entry;
        }

        EntityManager.AddComponents(ent, registry, false);

        foreach (var held in _hands.EnumerateHeld(ent.Owner).ToArray())
        {
            if (!HasComp<GunComponent>(held))
                continue;

            Unwield(ent, held);

            if (!TryFindStow(ent, held, out var bag)
                || !_hands.TryDrop(ent.Owner, held, checkActionBlocker: false)
                || !_storage.Insert(bag, held, out _, playSound: false))
                _hands.TryPickupAnyHand(ent, held, false, animate: false);
        }
    }

    /// <summary>Takes the built-in gun off again and draws the kit gun from the bag, hand or floor.</summary>
    public void Rearm(Entity<MobInventoryComponent> ent)
    {
        if (!ent.Comp.Armed || !ent.Comp.Gunner)
            return;

        RemoveBuiltIn(ent);
        if (!TryGetHeldGun(ent, out var gun))
        {
            if (!TryComp<MobItemUseComponent>(ent, out var use) || !_items.TryFindItem((ent, use), GunWhitelist, false, out gun))
                return;

            Unstow(gun);
            if (!_hands.TryPickupAnyHand(ent, gun, false, animate: false))
                return;
        }

        Ready(ent, gun);
    }

    /// <summary>Rolls the mob's loot bundles and notes every entry they list, spawning nothing yet.</summary>
    private void RollLoot(Entity<MobInventoryComponent> ent)
    {
        _loot.Clear();
        _listed.Clear();

        foreach (var slot in ent.Comp.LootSlots)
        {
            if (!_inventory.TryGetSlotEntity(ent, slot, out var bundle)
                || !TryComp<SpawnItemsOnUseComponent>(bundle, out var spawn))
                continue;

            _loot.Add((slot, bundle.Value, EntitySpawnCollection.GetSpawns(spawn.Items, _random)));
            foreach (var entry in spawn.Items)
            {
                if (entry.PrototypeId is { } id)
                    _listed.Add((id, entry.SpawnProbability));
            }
        }
    }

    /// <summary>The gun the mob's loot gives it: the first one rolled, else the likeliest one listed.</summary>
    private bool TryPickLootGun(
        Entity<MobInventoryComponent> ent,
        out EntProtoId gun,
        out EntProtoId? caseAmmo,
        out List<string>? rolledIn,
        out int rolledAt)
    {
        foreach (var (_, _, rolled) in _loot)
        {
            for (var i = 0; i < rolled.Count; i++)
            {
                if (!TryGetGun(rolled[i], out gun, out caseAmmo) || ent.Comp.SkipGuns.Contains(gun))
                    continue;

                rolledIn = rolled;
                rolledAt = i;
                return true;
            }
        }

        rolledIn = null;
        rolledAt = 0;
        gun = default;
        caseAmmo = null;
        var best = 0f;
        foreach (var (id, prob) in _listed)
        {
            if (prob <= best || !TryGetGun(id, out var listed, out var listedAmmo) || ent.Comp.SkipGuns.Contains(listed))
                continue;

            best = prob;
            gun = listed;
            caseAmmo = listedAmmo;
        }

        return best > 0f;
    }

    /// <summary>Reads a loot entry as a gun. A weapon case counts as its gun, with the case's magazine.</summary>
    private bool TryGetGun(string id, out EntProtoId gun, out EntProtoId? caseAmmo)
    {
        gun = default;
        caseAmmo = null;
        if (!_proto.TryIndex<EntityPrototype>(id, out var proto))
            return false;

        if (proto.TryComp<GunComponent>(out _, _factory))
        {
            gun = id;
            return true;
        }

        if (!proto.TryComp<StorageFillComponent>(out var fill, _factory))
            return false;

        var found = false;
        foreach (var entry in fill.Contents)
        {
            if (entry.PrototypeId is not { } inside || !_proto.TryIndex<EntityPrototype>(inside, out var insideProto))
                continue;

            if (insideProto.TryComp<GunComponent>(out _, _factory))
            {
                gun = inside;
                found = true;
            }
            else
            {
                caseAmmo ??= inside;
            }
        }

        return found;
    }

    /// <summary>What a loot gun reloads from. False when the mob cannot keep that gun fed.</summary>
    private bool TryGetLootAmmo(
        Entity<MobInventoryComponent> ent,
        EntityUid gun,
        EntProtoId gunProto,
        EntProtoId? caseAmmo,
        MobWeaponKitPrototype? kit,
        out EntProtoId? ammo,
        out int spares)
    {
        ammo = null;
        spares = 0;
        if (kit != null && kit.Weapon == gunProto)
        {
            ammo = kit.Ammo;
            spares = kit.Spares;
            return true;
        }

        if (TryGetSlot(gun, MagazineSlot, out var slot))
        {
            if (caseAmmo != null)
                ammo = caseAmmo;
            else if (slot.Item is { } magazine && GetAmmo(magazine) > 0 && MetaData(magazine).EntityPrototype is { } magProto)
                ammo = magProto.ID;

            spares = ent.Comp.MagazineSpares;
            return ammo != null;
        }

        if (TryGetContainerSlot(gun, out var container))
        {
            ammo = container.StartingItem ?? kit?.Ammo;
            spares = ent.Comp.RoundSpares;
            return ammo != null;
        }

        if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
        {
            if (kit is { Ammo: { } loader, Weapon: { } kitWeapon }
                && _proto.Index<EntityPrototype>(kitWeapon).TryComp<RevolverAmmoProviderComponent>(out var kitRevolver, _factory)
                && kitRevolver.FillPrototype == revolver.FillPrototype)
            {
                ammo = loader;
                spares = kit.Spares;
                return true;
            }

            ammo = revolver.FillPrototype;
            spares = ent.Comp.RoundSpares;
            return ammo != null;
        }

        if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
        {
            if (ballistic.Proto is not { } round)
                return false;

            ammo = round;
            spares = ent.Comp.RoundSpares;
        }

        return true;
    }

    /// <summary>Removes one rolled copy of the entry from the loot.</summary>
    private void RemoveRolled(string id)
    {
        foreach (var (_, _, rolled) in _loot)
        {
            if (rolled.Remove(id))
                return;
        }
    }

    /// <summary>Puts the rolled loot into real bags in place of the loot bundles.</summary>
    private void StowLoot(Entity<MobInventoryComponent> ent, EntityCoordinates coordinates)
    {
        _bags.Clear();
        _rolled.Clear();

        foreach (var (slot, bundle, rolled) in _loot)
        {
            Del(bundle);

            var index = 0;
            if (ent.Comp.Bags.TryGetValue(slot, out var bagProto))
            {
                var bag = SpawnAttachedTo(bagProto, coordinates);
                if (_inventory.TryEquip(ent, bag, slot, true, true))
                {
                    index = _bags.Count;
                    _bags.Add(bag);
                }
                else
                {
                    Del(bag);
                }
            }

            foreach (var id in rolled)
            {
                AddRolled(id, index);
            }
        }

        _loot.Clear();

        foreach (var (slot, bagProto) in ent.Comp.Bags)
        {
            if (_inventory.TryGetSlotEntity(ent, slot, out _))
                continue;

            var bag = SpawnAttachedTo(bagProto, coordinates);
            if (_inventory.TryEquip(ent, bag, slot, true, true))
                _bags.Add(bag);
            else
                Del(bag);
        }

        AddWornBags(ent);

        foreach (var (id, bag) in _rolled)
        {
            if (!_proto.Index<EntityPrototype>(id).TryComp<ItemComponent>(out _, _factory))
            {
                ent.Comp.Overflow.Add(id);
                continue;
            }

            var item = SpawnAttachedTo(id, coordinates);
            if (TryStow(item, bag))
                continue;

            Del(item);
            ent.Comp.Overflow.Add(id);
        }
    }

    /// <summary>Queues a rolled loot entry for a bag, rolling an entity table spawner into its contents.</summary>
    private void AddRolled(string id, int bag)
    {
        if (!_proto.TryIndex<EntityPrototype>(id, out var proto))
            return;

        if (!proto.TryComp<EntityTableSpawnerComponent>(out var table, _factory))
        {
            _rolled.Add((id, bag));
            return;
        }

        foreach (var sub in _tables.GetSpawns(table.Table))
        {
            _rolled.Add((sub, bag));
        }
    }

    /// <summary>Adds the storage worn in the mob's stow slots to the bags.</summary>
    private void AddWornBags(Entity<MobInventoryComponent> ent)
    {
        foreach (var slot in ent.Comp.StowSlots)
        {
            if (_inventory.TryGetSlotEntity(ent, slot, out var worn)
                && HasComp<StorageComponent>(worn)
                && !_bags.Contains(worn.Value))
                _bags.Add(worn.Value);
        }
    }

    /// <summary>Rolls the mob's supplies and puts them in its bags. One that fits nowhere is not given.</summary>
    private void GiveSupplies(Entity<MobInventoryComponent> ent, EntityCoordinates coordinates)
    {
        GiveSupplies(ent.Comp.Supplies, coordinates);
        GiveSupplies(ent.Comp.ExtraSupplies, coordinates);
    }

    private void GiveSupplies(List<MobSupply> supplies, EntityCoordinates coordinates)
    {
        foreach (var supply in supplies)
        {
            for (var i = 0; i < supply.Amount; i++)
            {
                if (!_random.Prob(supply.Chance))
                    continue;

                var item = SpawnAttachedTo(supply.Id, coordinates);
                if (!TryStow(item, 0))
                    Del(item);
            }
        }
    }

    /// <summary>Puts the item into the first bag that takes it, starting at the given index.</summary>
    private bool TryStow(EntityUid item, int first)
    {
        for (var i = 0; i < _bags.Count; i++)
        {
            if (_storage.Insert(_bags[(first + i) % _bags.Count], item, out _, playSound: false))
                return true;
        }

        return false;
    }

    private void OnMobStateChanged(Entity<MobInventoryComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.OldMobState != MobState.Alive || ent.Comp.Overflow.Count == 0)
            return;

        var coordinates = Transform(ent).Coordinates;
        foreach (var id in ent.Comp.Overflow)
        {
            SpawnAttachedTo(id, coordinates);
        }

        ent.Comp.Overflow.Clear();
    }

    private void CollectInhand(Entity<MobInventoryComponent> ent, EntityCoordinates coordinates)
    {
        if (!TryComp<LoadoutComponent>(ent, out var loadout) || loadout.StartingGear == null)
            return;

        _inhand.Clear();
        foreach (var id in loadout.StartingGear)
        {
            if (!_proto.TryIndex(id, out var gear))
                continue;

            foreach (var item in gear.Inhand)
            {
                _inhand.Add(item);
            }
        }

        if (_inhand.Count == 0)
            return;

        _dropped.Clear();
        _lookup.GetEntitiesInRange(coordinates, InhandRange, _dropped, LookupFlags.Uncontained);
        foreach (var item in _dropped)
        {
            if (MetaData(item).EntityPrototype is { } proto && _inhand.Contains(proto.ID) && !TryStow(item, 0))
                _hands.TryPickupAnyHand(ent, item, false, animate: false);
        }
    }
}

using System.Linq;
using System.Numerics;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;

namespace Content.Server._WG.Numob;

public sealed partial class MobInventorySystem
{
    /// <summary>Finds a worn bag that takes the item.</summary>
    private bool TryFindStow(EntityUid uid, EntityUid item, out EntityUid bag)
    {
        bag = default;
        if (!_inventory.TryGetContainerSlotEnumerator(uid, out var slots))
            return false;

        while (slots.MoveNext(out var slot))
        {
            foreach (var worn in slot.ContainedEntities)
            {
                if (!TryComp<StorageComponent>(worn, out var storage) || !_storage.CanInsert(worn, item, out _, storage))
                    continue;

                bag = worn;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when the held gun is dry and its draw slot, a module's own place for it or a worn bag takes it.
    /// </summary>
    public bool CanStowGun(EntityUid uid)
    {
        if (!HasComp<MobInventoryComponent>(uid) || !TryGetHeldGun(uid, out var gun) || !IsDry(uid))
            return false;

        if (IsDrawnGun(uid, gun))
            return true;

        var ask = new MobStowGunEvent(gun, false);
        RaiseLocalEvent(uid, ref ask);
        return ask.Handled || TryFindStow(uid, gun, out _);
    }

    /// <summary>
    /// Puts the held gun away: a drawn one back where it came from and the next best weapon out, else where a module
    /// keeps it, else into a worn bag. It stays in hand when nothing takes it.
    /// </summary>
    public bool StowGun(EntityUid uid)
    {
        if (!TryGetHeldGun(uid, out var gun))
            return false;

        if (TryComp<MobInventoryComponent>(uid, out var inv))
            inv.StowedGun = gun;
        var stow = new MobStowGunEvent(gun, true);
        RaiseLocalEvent(uid, ref stow);
        if (stow.Handled)
            return true;

        if (IsDrawnGun(uid, gun))
            return HolsterDry(uid, gun);

        if (!TryFindStow(uid, gun, out var bag))
            return false;

        Unwield(uid, gun);

        if (!_hands.TryDrop(uid, gun, checkActionBlocker: false))
            return false;

        if (_storage.Insert(bag, gun, out _, playSound: false))
            return true;

        _hands.TryPickupAnyHand(uid, gun, false, animate: false);
        return false;
    }

    /// <summary>
    /// Unwields the item and deletes its grips at once: unwielding only queues them for deletion, which would keep
    /// the hand full for the rest of the tick.
    /// </summary>
    public void Unwield(EntityUid uid, EntityUid item)
    {
        if (!TryComp<WieldableComponent>(item, out var wieldable) || !wieldable.Wielded)
            return;

        _wield.TryUnwield(item, wieldable, uid, true);
        _grips.Clear();
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (TryComp<VirtualItemComponent>(held, out var virt) && virt.BlockingEntity == item)
                _grips.Add(held);
        }

        foreach (var grip in _grips)
        {
            Del(grip);
        }

        _grips.Clear();
    }

    /// <summary>Wields the item if it can be, first freeing a hand by stowing what else the mob holds.</summary>
    public void Wield(EntityUid uid, EntityUid item)
    {
        if (!TryComp<WieldableComponent>(item, out var wieldable) || wieldable.Wielded)
            return;

        // Never by dropping: the item to wield is the active one.
        FreeHand(uid, drop: false);
        if (_wield.CanWield(item, wieldable, uid, true))
            _wield.TryWield(item, wieldable, uid);
    }

    /// <summary>
    /// Unwields the gun, then frees a hand by stowing a held item or, with <paramref name="drop"/>, dropping the active
    /// one.
    /// </summary>
    public void FreeHand(EntityUid uid, bool drop = true)
    {
        if (TryGetHeldGun(uid, out var gun))
            Unwield(uid, gun);

        if (_hands.TryGetEmptyHand(uid, out _))
            return;

        var keep = gun.IsValid() ? gun : _hands.GetActiveItem(uid) ?? default;
        foreach (var held in _hands.EnumerateHeld(uid).ToArray())
        {
            if (held == keep || HasComp<VirtualItemComponent>(held))
                continue;

            StowHeld(uid, held);
            return;
        }

        if (drop)
            _hands.TryDrop(uid, checkActionBlocker: false);
    }

    /// <summary>Puts away everything the mob holds, throwing what fits nowhere along <paramref name="away"/>.</summary>
    public void PutAwayHeld(EntityUid uid, Vector2 away, float distance)
    {
        if (TryGetHeldGun(uid, out var gun))
            Unwield(uid, gun);

        foreach (var held in _hands.EnumerateHeld(uid).ToArray())
        {
            if (HasComp<VirtualItemComponent>(held))
                continue;

            if (CanStowHeld(uid, held))
                StowHeld(uid, held);
            else if (_hands.TryDrop(uid, held, checkActionBlocker: false))
                _throwing.TryThrow(held, away * distance, 5f, uid, recoil: false);
        }
    }

    /// <summary>
    /// Puts a held item in a bag or spare slot, else drops it at its feet unless <paramref name="mayDrop"/> is false.
    /// False if still held.
    /// </summary>
    public bool StowHeld(EntityUid uid, EntityUid item, bool mayDrop = true)
    {
        var stow = TryFindStow(uid, item, out var bag);
        var spare = stow ? null : FindSpareSlot(uid, item);
        if (!stow && spare == null && !mayDrop)
            return false;

        if (!_hands.TryDrop(uid, item, checkActionBlocker: false))
            return false;

        if (stow && _storage.Insert(bag, item, out _, playSound: false))
            return true;

        if (spare != null)
            _inventory.TryEquip(uid, item, spare, true, true);

        return true;
    }

    /// <summary>Whether a held item has a bag or spare slot to go to, so stowing it keeps it on the mob.</summary>
    public bool CanStowHeld(EntityUid uid, EntityUid item)
    {
        return TryFindStow(uid, item, out _) || FindSpareSlot(uid, item) != null;
    }

    private string? FindSpareSlot(EntityUid uid, EntityUid item)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp))
            return null;

        foreach (var slot in comp.SpareSlots)
        {
            if (_inventory.CanEquip(uid, item, slot, out _))
                return slot;
        }

        return null;
    }

    /// <summary>Takes the item out of whatever container holds it.</summary>
    public void Unstow(EntityUid item)
    {
        if (_container.TryGetContainingContainer((item, null, null), out var holder))
            _container.Remove(item, holder, force: true);
    }

    /// <summary>Racks the gun if it needs it, makes its hand active and wields it.</summary>
    public void Ready(EntityUid uid, EntityUid gun)
    {
        Rack(uid, gun);

        if (!_hands.IsHolding(uid, gun, out var hand))
            return;

        _hands.TrySetActiveHand(uid, hand.Name);
        Wield(uid, gun);
    }

    public bool DrawStowed(EntityUid uid)
    {
        if (TryGetHeldGun(uid, out _))
            return true;

        if (!TryGetStowedGun(uid, out var gun))
            return false;

        FreeHand(uid);
        Unstow(gun);
        if (!_hands.TryPickupAnyHand(uid, gun, false, animate: false))
            return false;

        Comp<MobInventoryComponent>(uid).StowedGun = null;
        return true;
    }

    private bool TryGetStowedGun(EntityUid uid, out EntityUid gun)
    {
        gun = default;
        if (!TryComp<MobInventoryComponent>(uid, out var comp)
            || _timing.CurTime < comp.GunAwayUntil
            || comp.StowedGun is not { } stowed
            || !Exists(stowed)
            || !_items.IsCarried(uid, stowed)
                && !(_items.IsFree(uid, stowed) && _interaction.InRangeUnobstructed(uid, stowed)))
            return false;

        gun = stowed;
        return true;
    }

    /// <summary>Frees both hands for a medical item and remembers what to draw afterwards.</summary>
    public bool PutGunAway(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp))
            return true;

        comp.GunAwayUntil = _timing.CurTime + comp.GunAwayTime;
        foreach (var held in _hands.EnumerateHeld(uid).ToArray())
        {
            if (!HasComp<GunComponent>(held) && !HasComp<VirtualItemComponent>(held) && !StowHeld(uid, held))
                _hands.TryDrop(uid, held, checkActionBlocker: false);
        }

        if (!TryGetHeldGun(uid, out var gun))
            return true;

        Unwield(uid, gun);
        if (!StowHeld(uid, gun))
            return false;

        comp.StowedGun = gun;
        comp.AwayGun = gun;
        return true;
    }

    /// <summary>Retrieves the weapon set aside for treatment.</summary>
    public void TakeGunBack(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp) || comp.GunAwayUntil == TimeSpan.Zero)
            return;

        comp.GunAwayUntil = TimeSpan.Zero;
        var away = comp.AwayGun;
        comp.AwayGun = null;
        if (away != null && comp.StowedGun == away && DrawStowed(uid) && TryGetHeldGun(uid, out var gun))
            Ready(uid, gun);
    }

    public bool TakeInto(EntityUid uid, EntityUid item)
    {
        if (!TryFindStow(uid, item, out var bag))
            return false;

        Unstow(item);
        return _storage.Insert(bag, item, out _, playSound: false);
    }
}

using System.Diagnostics.CodeAnalysis;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server._WG.Numob;

/// <summary>Raised on a mob that just drew a weapon into its active hand (<see cref="MobInventorySystem.TryDraw"/>).</summary>
[ByRefEvent]
public readonly record struct MobWeaponDrawnEvent(EntityUid Weapon);

/// <summary>
/// Drawing from and holstering to equipment slots (<see cref="MobInventoryComponent.DrawSlots"/>): the best weapon in
/// a slot goes into the active hand in one container move and back into its slot afterwards. A weapon picked up is
/// drawn where it is held and holstered in the first free slot that takes it.
/// </summary>
public sealed partial class MobInventorySystem
{
    /// <summary>Whether the drawn weapon is still in hand.</summary>
    public bool IsDrawn(EntityUid uid)
    {
        return TryComp<MobInventoryComponent>(uid, out var comp) && IsDrawn(uid, comp);
    }

    private bool IsDrawn(EntityUid uid, MobInventoryComponent comp)
    {
        return comp.Drawn is { } drawn && !TerminatingOrDeleted(drawn) && _hands.IsHolding(uid, drawn, out _);
    }

    /// <summary>
    /// Whether a mob with draw slots has nothing drawn but a weapon it could draw. A gun put away on purpose, to free
    /// both hands for treatment, is not drawable until it is taken back.
    /// </summary>
    public bool CanDraw(EntityUid uid)
    {
        return TryComp<MobInventoryComponent>(uid, out var comp) && comp.DrawSlots.Count > 0 && !IsDrawn(uid, comp)
               && _timing.CurTime >= comp.GunAwayUntil
               && HasAnyWeapon(uid, comp);
    }

    /// <summary>Whether the mob holds a weapon, has one in a draw slot or carries one put away.</summary>
    private bool HasAnyWeapon(EntityUid uid, MobInventoryComponent comp)
    {
        return FindHeldWeapon(uid, comp) != null || FindSlotWeapon(uid, comp, out _, out _)
               || TryGetCarriedWeapon(uid, false, out _);
    }

    /// <summary>
    /// Puts the best weapon into the active hand: one in a draw slot, unless one already held scores as well. True
    /// when a weapon is in hand afterwards, including one already drawn. A mob with no draw slots only answers
    /// whether it holds a weapon.
    /// </summary>
    public bool TryDraw(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp))
            return false;
        if (IsDrawn(uid, comp))
            return true;
        if (comp.DrawSlots.Count == 0)
            return FindHeldWeapon(uid, comp) != null || DrawCarried(uid, comp);

        comp.Drawn = null;
        comp.HolsterSlot = null;

        var found = FindSlotWeapon(uid, comp, out var item, out var slot);
        // A weapon already in hand, such as one picked up, unless a slot holds a better one (a work tool swings too).
        if (FindHeldWeapon(uid, comp) is { } held
            && (!found || WeaponScore(comp, held, null) >= WeaponScore(comp, item!.Value, slot)))
        {
            SetDrawn(uid, comp, held, null);
            return true;
        }

        if (!found || item == null || slot == null)
            return DrawCarried(uid, comp);

        // With something in each hand, such as two drinks, one is put away or the weapon has no hand to go to.
        if (!_hands.TryGetEmptyHand(uid, out _))
            FreeHand(uid);

        if (!TakeFromSlot(uid, item.Value, slot))
            return false;

        SetDrawn(uid, comp, item.Value, slot);
        return true;
    }

    /// <summary>
    /// Takes the item into any free hand: straight out of its slot when the containers allow it, else unequipped
    /// first and put back if no hand takes it.
    /// </summary>
    public bool TakeFromSlot(EntityUid uid, EntityUid item, string? slot)
    {
        if (_hands.TryPickupAnyHand(uid, item, checkActionBlocker: false, animateUser: false, animate: false))
            return true;

        if (slot == null || !_inventory.TryUnequip(uid, slot, silent: true, force: true))
            return false;

        if (_hands.TryPickupAnyHand(uid, item, checkActionBlocker: false, animateUser: false, animate: false))
            return true;

        _inventory.TryEquip(uid, item, slot, silent: true, force: true);
        return false;
    }

    /// <summary>Makes the held weapon the drawn one, in the active hand and wielded.</summary>
    private void SetDrawn(EntityUid uid, MobInventoryComponent comp, EntityUid weapon, string? slot)
    {
        // Combat shoots with the active hand; a two-handed weapon fires with its wielded spread.
        _hands.TrySelect(uid, weapon);
        Wield(uid, weapon);
        comp.Drawn = weapon;
        comp.HolsterSlot = slot;
        RaiseDrawn(uid, weapon);
    }

    /// <summary>Draws the weapon the mob put away in its bags (<see cref="TryGetCarriedWeapon"/>), a gun first.</summary>
    private bool DrawCarried(EntityUid uid, MobInventoryComponent comp)
    {
        if (!TryGetCarriedWeapon(uid, false, out var gun))
            return false;

        FreeHand(uid);
        Unstow(gun);
        if (!_hands.TryPickupAnyHand(uid, gun, checkActionBlocker: false, animateUser: false, animate: false))
            return false;

        SetDrawn(uid, comp, gun, null);
        return true;
    }

    private void RaiseDrawn(EntityUid uid, EntityUid weapon)
    {
        var ev = new MobWeaponDrawnEvent(weapon);
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>Whether the mob has a drawn weapon and somewhere on it to put that weapon away.</summary>
    public bool CanHolster(EntityUid uid)
    {
        return TryComp<MobInventoryComponent>(uid, out var comp) && IsDrawn(uid, comp) && comp.Drawn is { } drawn
               && CanHolster(uid, comp, drawn);
    }

    private bool CanHolster(EntityUid uid, MobInventoryComponent comp, EntityUid drawn)
    {
        if (comp.HolsterSlot is { } slot)
            return !_inventory.TryGetSlotEntity(uid, slot, out _) && _inventory.CanEquip(uid, drawn, slot, out _);

        foreach (var name in comp.DrawSlots)
        {
            if (!_inventory.TryGetSlotEntity(uid, name, out _) && _inventory.CanEquip(uid, drawn, name, out _))
                return true;
        }

        return CanStowHeld(uid, drawn);
    }

    /// <summary>Puts the drawn weapon back into the slot it came from. Safe to call at any time.</summary>
    public void TryHolster(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp))
            return;

        if (comp.Drawn is not { } drawn)
        {
            // A weapon it was spawned holding was never drawn: into a draw slot it is drawn from again, if one is free.
            if (FindHeldWeapon(uid, comp) is { } held)
            {
                Unwield(uid, held);
                EquipAnyDrawSlot(uid, comp, held);
            }
            return;
        }

        if (TerminatingOrDeleted(drawn) || !_hands.IsHolding(uid, drawn, out _))
        {
            comp.Drawn = null;
            comp.HolsterSlot = null;
            return;
        }

        // Nowhere on the mob to put it: it stays drawn, one-handed so the other hand is free, rather than going on the
        // floor, which would read as lost.
        Unwield(uid, drawn);
        if (!CanHolster(uid, comp, drawn))
            return;

        if (comp.HolsterSlot is { } slot)
        {
            if (!_inventory.TryEquip(uid, drawn, slot, silent: true, force: true))
                return;
        }
        // A weapon picked up has no slot of its own: the first draw slot that takes it, else a bag or spare slot.
        else if (!EquipAnyDrawSlot(uid, comp, drawn) && !StowHeld(uid, drawn, mayDrop: false))
            return;

        comp.Drawn = null;
        comp.HolsterSlot = null;
    }

    /// <summary>
    /// Readies the drawn gun: racks it when it has rounds, or fills a bottomless one back up. True when it can fire.
    /// Empty with ammo to fetch, numob's reload takes over; dry, numob's stow holsters it and draws the next.
    /// </summary>
    public bool TryReady(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp) || comp.Drawn is not { } gun
            || !IsDrawn(uid, comp) || !HasComp<GunComponent>(gun))
            return false;

        if (GetAmmo(gun) <= 0 && !RefillBottomless(uid, gun))
            return false;

        Ready(uid, gun);
        return GetAmmo(gun) > 0;
    }

    /// <summary>Whether the mob has a weapon in hand or one in a draw slot.</summary>
    public bool HasWeapon(EntityUid uid)
    {
        return TryComp<MobInventoryComponent>(uid, out var comp)
               && (IsDrawn(uid, comp) || HasAnyWeapon(uid, comp));
    }

    /// <summary>Whether the mob has in hand, or would draw, a gun it can fire.</summary>
    public bool HasLoadedGun(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp))
            return false;

        EntityUid? gun = null;
        if (IsDrawn(uid, comp))
            gun = comp.Drawn;
        else if (FindSlotWeapon(uid, comp, out var best, out _))
            gun = best;
        else if (TryGetCarriedGun(uid, out var carried))
            gun = carried;

        return gun is { } held && HasComp<GunComponent>(held) && (GetAmmo(held) > 0 || CarriesAmmo(uid, held));
    }

    /// <summary>Whether a draw slot holds a gun the mob can fire or feed.</summary>
    private bool HasSlotGun(EntityUid uid, MobInventoryComponent comp)
    {
        return FindSlotWeapon(uid, comp, out var item, out _) && HasComp<GunComponent>(item);
    }

    /// <summary>Whether the gun is the weapon the mob drew from a slot or in hand.</summary>
    private bool IsDrawnGun(EntityUid uid, EntityUid gun)
    {
        return TryComp<MobInventoryComponent>(uid, out var comp) && comp.Drawn == gun && IsDrawn(uid, comp);
    }

    /// <summary>Holsters a dry drawn gun and draws the next best weapon. False when it stays in hand.</summary>
    private bool HolsterDry(EntityUid uid, EntityUid gun)
    {
        TryHolster(uid);
        if (IsDrawnGun(uid, gun))
            return false;

        TryDraw(uid);
        return true;
    }

    private bool EquipAnyDrawSlot(EntityUid uid, MobInventoryComponent comp, EntityUid item)
    {
        foreach (var name in comp.DrawSlots)
        {
            if (!_inventory.TryGetSlotEntity(uid, name, out _) && _inventory.TryEquip(uid, item, name, silent: true))
                return true;
        }

        return false;
    }

    /// <summary>The best weapon already in the mob's hands, such as one it picked up.</summary>
    private EntityUid? FindHeldWeapon(EntityUid uid, MobInventoryComponent comp)
    {
        EntityUid? item = null;
        var best = 0;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            var score = WeaponScore(comp, held, null);
            if (score <= best)
                continue;

            best = score;
            item = held;
        }

        return item;
    }

    private bool FindSlotWeapon(EntityUid uid, MobInventoryComponent comp,
        [NotNullWhen(true)] out EntityUid? item, [NotNullWhen(true)] out string? slot)
    {
        item = null;
        slot = null;
        var best = 0;
        foreach (var name in comp.DrawSlots)
        {
            if (!_inventory.TryGetSlotEntity(uid, name, out var candidate))
                continue;

            var score = WeaponScore(comp, candidate.Value, name);
            if (score <= best)
                continue;

            best = score;
            item = candidate;
            slot = name;
        }

        return item != null;
    }

    /// <summary>
    /// Tanks and grenades swing hard but are no weapons.
    /// </summary>
    private bool NotAWeapon(EntityUid item)
    {
        return HasComp<GasTankComponent>(item) || HasComp<OnUseTimerTriggerComponent>(item);
    }

    /// <summary>
    /// A gun it can fire or feed in the first draw slot over any other gun, over anything that swings. Tanks and
    /// grenades are no weapons.
    /// </summary>
    private int WeaponScore(MobInventoryComponent comp, EntityUid item, string? slot)
    {
        if (NotAWeapon(item))
            return 0;
        if (HasComp<GunComponent>(item))
        {
            if (GetAmmo(item) <= 0 && !CarriesAmmo(Transform(item).ParentUid, item))
                return 0;

            return comp.DrawSlots.Count > 0 && slot == comp.DrawSlots[0] ? 3 : 2;
        }

        return Hurts(item) ? 1 : 0;
    }

    /// <summary>
    /// Whether a swing with the item does anything: harm, stamina harm, or harm once it is switched on. A drink or a
    /// carton swings for nothing.
    /// </summary>
    private bool Hurts(EntityUid item)
    {
        return TryComp<MeleeWeaponComponent>(item, out var melee)
               && (melee.Damage.AnyPositive()
                   || HasComp<StaminaDamageOnHitComponent>(item)
                   || HasComp<ItemToggleMeleeWeaponComponent>(item));
    }
}

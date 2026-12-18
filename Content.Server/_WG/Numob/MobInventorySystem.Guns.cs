using System.Diagnostics.CodeAnalysis;
using Content.Server.Power.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;

namespace Content.Server._WG.Numob;

public sealed partial class MobInventorySystem
{
    private void OnGunCandidate(Entity<GunComponent> ent, ref MobItemCandidateEvent args)
    {
        if (!IsUsableGun(args.User, ent))
            args.Cancelled = true;
    }

    /// <summary>
    /// True when the mob has no gun it can feed and nothing to draw from a slot, and holds no melee weapon or has a
    /// gun active.
    /// </summary>
    public bool IsUnarmed(EntityUid uid)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp) || !TryComp<HandsComponent>(uid, out var hands) || hands.Count == 0)
            return false;

        if (TryGetHeldGun(uid, out _) && !IsDry(uid) || HandsBusy(uid))
            return false;

        if (comp.DrawSlots.Count > 0 && FindSlotWeapon(uid, comp, out _, out _)
            || TryGetCarriedWeapon(uid, false, out _))
            return false;

        var melee = false;
        foreach (var held in _hands.EnumerateHeld(uid))
        {
            melee |= !HasComp<GunComponent>(held) && HasComp<MeleeWeaponComponent>(held);
        }

        return !melee || _hands.GetActiveItem(uid) is { } active && HasComp<GunComponent>(active);
    }

    /// <summary>True for a mob that came with a gun and has none in hand or in a draw slot that it can fire.</summary>
    public bool LostGun(EntityUid uid)
    {
        return TryComp<MobInventoryComponent>(uid, out var comp)
            && comp.Gunner
            && (!TryGetHeldGun(uid, out _) || IsDry(uid))
            && !HasSlotGun(uid, comp)
            && !TryGetCarriedGun(uid, out _)
            && !HandsBusy(uid);
    }

    /// <summary>
    /// A gun the mob can fire or feed that it carries in its worn kit or bags, not in hand: its own gun put away.
    /// Rearm, draw and holster all read this, so putting a gun in the bag never reads as losing it.
    /// </summary>
    public bool TryGetCarriedGun(EntityUid uid, out EntityUid gun)
    {
        return TryGetCarriedWeapon(uid, true, out gun);
    }

    /// <summary>
    /// A weapon the mob carries in its worn kit or bags, not in hand: a gun it can fire or feed, else (unless
    /// <paramref name="gunsOnly"/>) a melee weapon worth drawing. A weapon put away is still its own.
    /// </summary>
    public bool TryGetCarriedWeapon(EntityUid uid, bool gunsOnly, out EntityUid weapon)
    {
        weapon = default;
        if (!_inventory.TryGetContainerSlotEnumerator(uid, out var slots))
            return false;

        EntityUid melee = default;
        while (slots.MoveNext(out var slot))
        {
            foreach (var worn in slot.ContainedEntities)
            {
                if (FindCarriedWeapon(uid, worn, 2, ref weapon, ref melee))
                    return true;
            }
        }

        // The gun it put down for a moment, within reach, is still its own, if it can still fire or feed it.
        if (TryGetStowedGun(uid, out var stowed) && IsUsableGun(uid, stowed))
        {
            weapon = stowed;
            return true;
        }

        weapon = melee;
        return !gunsOnly && melee.IsValid();
    }

    /// <summary>Minimum total damage for a carried melee weapon to count as one, as the melee rearm asks.</summary>
    private const float CarriedMeleeDamage = 8f;

    private bool FindCarriedWeapon(EntityUid uid, EntityUid item, int depth, ref EntityUid gun, ref EntityUid melee)
    {
        if (HasComp<GunComponent>(item))
        {
            if (!IsUsableGun(uid, item))
                return false;

            gun = item;
            return true;
        }

        if (!melee.IsValid() && !NotAWeapon(item) && TryComp<MeleeWeaponComponent>(item, out var swing)
            && swing.Damage.GetTotal().Float() >= CarriedMeleeDamage)
            melee = item;

        if (depth <= 0 || !TryComp<StorageComponent>(item, out var storage))
            return false;

        foreach (var inside in storage.Container.ContainedEntities)
        {
            if (FindCarriedWeapon(uid, inside, depth - 1, ref gun, ref melee))
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when the mob should look for a gun: it lost the one it came with, or it is unarmed and prefers guns
    /// (<see cref="MobInventoryComponent.PrefersGuns"/>).
    /// </summary>
    public bool WantsGun(EntityUid uid)
    {
        return LostGun(uid) || CompOrNull<MobInventoryComponent>(uid)?.PrefersGuns == true && IsUnarmed(uid);
    }

    /// <summary>True when the gun has rounds or the mob carries ammo for it.</summary>
    private bool IsUsableGun(EntityUid uid, EntityUid gun)
    {
        return GetAmmo(gun) > 0
            || TryGetAmmoWhitelist(gun, out var whitelist, out _)
            && _items.Carries(uid, whitelist);
    }

    /// <summary>Finds the gun in the active hand, else any held gun.</summary>
    public bool TryGetHeldGun(EntityUid uid, out EntityUid gun)
    {
        gun = default;
        if (!TryComp<HandsComponent>(uid, out var hands))
            return false;

        if (_hands.GetActiveItem((uid, hands)) is { } active && HasComp<GunComponent>(active))
        {
            gun = active;
            return true;
        }

        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (!HasComp<GunComponent>(held))
                continue;

            gun = held;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Counts the unspent rounds in a gun or magazine. Spent shells a pump gun keeps and the spent case a bolt-action
    /// gun keeps in its chamber don't count.
    /// </summary>
    public int GetAmmo(EntityUid uid)
    {
        if (TryComp<RevolverAmmoProviderComponent>(uid, out var revolver))
        {
            var unspent = 0;
            for (var i = 0; i < revolver.Capacity; i++)
            {
                if (revolver.Chambers[i] == true
                    || TryComp<CartridgeAmmoComponent>(revolver.AmmoSlots[i], out var cartridge) && !cartridge.Spent)
                    unspent++;
            }

            return unspent;
        }

        var ammo = new GetAmmoCountEvent();
        RaiseLocalEvent(uid, ref ammo);
        return Math.Max(0, ammo.Count - SpentShells(uid) - SpentChamber(uid));
    }

    /// <summary>Spent shells a pump gun keeps until it is racked.</summary>
    private int SpentShells(EntityUid gun)
    {
        if (!TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic) || ballistic.AutoCycle)
            return 0;

        var spent = 0;
        foreach (var shell in ballistic.Entities)
        {
            if (TryComp<CartridgeAmmoComponent>(shell, out var cartridge) && cartridge.Spent)
                spent++;
        }

        return spent;
    }

    /// <summary>1 when a chamber gun still holds the spent case of its last shot, as a bolt-action does until racked.</summary>
    private int SpentChamber(EntityUid gun)
    {
        return HasComp<ChamberMagazineAmmoProviderComponent>(gun)
            && TryGetSlot(gun, ChamberSlot, out var slot)
            && slot.Item is { } round
            && TryComp<CartridgeAmmoComponent>(round, out var cartridge)
            && cartridge.Spent
                ? 1
                : 0;
    }

    /// <summary>True when the shell a pump gun fires next is spent.</summary>
    private bool PumpNeedsRack(EntityUid gun)
    {
        if (!TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic)
            || ballistic.AutoCycle
            || !ballistic.Cycleable
            || ballistic.Entities.Count == 0)
            return false;

        var next = ballistic.Entities[ballistic.FireInLoadOrder ? 0 : ballistic.Entities.Count - 1];
        return TryComp<CartridgeAmmoComponent>(next, out var cartridge) && cartridge.Spent;
    }

    /// <summary>Racks a pump gun through its cycle verb, since using it in hand wields or unwields it.</summary>
    private void RackPump(EntityUid uid, EntityUid gun)
    {
        var text = Loc.GetString("gun-ballistic-cycle");
        foreach (var verb in _verbs.GetLocalVerbs(gun, uid, typeof(Verb)))
        {
            if (verb.Text != text)
                continue;

            _verbs.ExecuteVerb(verb, uid, gun);
            return;
        }
    }

    /// <summary>
    /// Racks a loaded gun that needs it: a pump gun through its cycle verb, a chamber gun by closing its open bolt or
    /// working it to clear an empty or spent chamber. Working the bolt never toggles the gun's wield.
    /// </summary>
    public void Rack(EntityUid uid, EntityUid gun)
    {
        if (GetAmmo(gun) == 0 || !NeedsRack(gun))
            return;

        if (PumpNeedsRack(gun))
        {
            RackPump(uid, gun);
            return;
        }

        if (!TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber))
            return;

        if (chamber.BoltClosed == null)
        {
            // Straight to the gun: a use-in-hand interaction would toggle its wield first.
            RaiseLocalEvent(gun, new UseInHandEvent(uid));
            return;
        }

        // Closing an open bolt chambers a round only into an empty chamber, so a spent case left there still needs
        // the bolt worked once more.
        if (chamber.BoltClosed == false)
            _gun.SetBoltClosed(gun, chamber, true, uid);

        if (NeedsRack(gun))
        {
            _gun.SetBoltClosed(gun, chamber, false, uid);
            _gun.SetBoltClosed(gun, chamber, true, uid);
        }
    }

    /// <summary>
    /// True when the gun is at capacity, or its single slot holds an item. Spent shells and a spent chambered case take
    /// room until the gun is racked.
    /// </summary>
    public bool IsFull(EntityUid gun)
    {
        return TryGetContainerSlot(gun, out var slot)
            ? slot.HasItem
            : GetAmmo(gun) + SpentShells(gun) + SpentChamber(gun) >= Capacity(gun);
    }

    /// <summary>
    /// Makes room for fresh rounds: racks spent shells out of a pump gun and empties a revolver with spent
    /// casings, whose chambers take nothing until they are cleared.
    /// </summary>
    public void ClearSpent(EntityUid uid, EntityUid gun)
    {
        if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
        {
            if (HasSpentCasing(revolver))
                _gun.EmptyRevolver(gun, revolver, uid);

            return;
        }

        if (!TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
            return;

        // Each rack ejects one shell; bounded in case the cycle verb is missing.
        for (var i = 0; i < ballistic.Capacity && PumpNeedsRack(gun); i++)
        {
            RackPump(uid, gun);
        }
    }

    private bool HasSpentCasing(RevolverAmmoProviderComponent revolver)
    {
        for (var i = 0; i < revolver.Capacity; i++)
        {
            if (revolver.Chambers[i] == false
                || TryComp<CartridgeAmmoComponent>(revolver.AmmoSlots[i], out var cartridge) && cartridge.Spent)
                return true;
        }

        return false;
    }

    /// <summary>The single slot of a gun that fires what is put straight into it, such as a crossbow.</summary>
    private bool TryGetContainerSlot(EntityUid gun, [NotNullWhen(true)] out ItemSlot? slot)
    {
        slot = null;
        return TryComp<ContainerAmmoProviderComponent>(gun, out var provider) && TryGetSlot(gun, provider.Container, out slot);
    }

    private bool Recharges(EntityUid gun)
    {
        return HasComp<RechargeBasicEntityAmmoComponent>(gun) || HasComp<BatterySelfRechargerComponent>(gun);
    }

    /// <summary>True when the gun has no rounds or needs racking before it fires.</summary>
    public bool IsEmpty(EntityUid gun)
    {
        return GetAmmo(gun) == 0 || NeedsRack(gun);
    }

    /// <summary>True when a pump gun holds a spent shell, or a chamber gun's bolt is open or its chamber empty or spent.</summary>
    private bool NeedsRack(EntityUid gun)
    {
        if (PumpNeedsRack(gun))
            return true;

        return TryComp<ChamberMagazineAmmoProviderComponent>(gun, out var chamber)
            && (chamber.BoltClosed == false
                || TryGetSlot(gun, ChamberSlot, out var slot) && (!slot.HasItem || SpentChamber(gun) > 0));
    }

    private bool TryGetSlot(EntityUid uid, string id, [NotNullWhen(true)] out ItemSlot? slot)
    {
        slot = null;
        return TryComp<ItemSlotsComponent>(uid, out var slots) && _slots.TryGetSlot(uid, id, out slot, slots);
    }

    /// <summary>True when the gun has no rounds left.</summary>
    public bool NeedsAmmo(EntityUid gun)
    {
        return GetAmmo(gun) == 0;
    }

    /// <summary>True for a gun with no magazine slot.</summary>
    public bool TakesLooseRounds(EntityUid gun)
    {
        return !TryGetSlot(gun, MagazineSlot, out _);
    }

    /// <summary>The whitelist of ammo the gun takes, and whether that ammo is a magazine.</summary>
    private bool TryGetAmmoWhitelist(EntityUid gun, [NotNullWhen(true)] out EntityWhitelist? whitelist, out bool magazine)
    {
        whitelist = null;
        magazine = TryGetSlot(gun, MagazineSlot, out var slot);
        if (magazine)
            whitelist = slot!.Whitelist;
        else if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
            whitelist = ballistic.Whitelist;
        else if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
            whitelist = revolver.Whitelist;
        else if (TryGetContainerSlot(gun, out var container))
            whitelist = container.Whitelist;

        return whitelist != null;
    }
}

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Server.PowerCell;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Content.Shared.Wieldable.Components;

namespace Content.Server._WG.Numob;

public sealed partial class MobInventorySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private PowerCellSystem _powerCell = default!;

    private void OnCartridgeCandidate(Entity<CartridgeAmmoComponent> ent, ref MobItemCandidateEvent args)
    {
        if (ent.Comp.Spent)
            args.Cancelled = true;
    }

    private void OnBallisticCandidate(Entity<BallisticAmmoProviderComponent> ent, ref MobItemCandidateEvent args)
    {
        var boxFor = args.Query.AmmoFor;

        // A gun with its own ammo, such as a pump shotgun, is judged by OnGunCandidate, and is never an ammo box.
        if (HasComp<GunComponent>(ent))
        {
            if (boxFor != null)
                args.Cancelled = true;

            return;
        }

        // A magazine for the gun is never a box, or the mob would pour its magazines into each other.
        if (GetAmmo(ent) <= args.Query.MinRounds || boxFor != null
            && (!(ent.Comp.MayTransfer && SharesTag(ent.Comp.Whitelist, boxFor))
                || _whitelist.IsWhitelistPass(args.Query.NotFor, ent)))
            args.Cancelled = true;
    }

    private static bool SharesTag(EntityWhitelist? a, EntityWhitelist b)
    {
        if (a?.Tags == null || b.Tags == null)
            return false;

        foreach (var tag in a.Tags)
        {
            if (b.Tags.Contains(tag))
                return true;
        }

        return false;
    }

    /// <summary>Finds ammo the gun takes, preferring a magazine above the early-reload share.</summary>
    public bool TryFindAmmo(EntityUid uid, EntityUid gun, out EntityUid item, bool remember = true)
    {
        item = default;
        if (TryGetAmmoWhitelist(gun, out var whitelist, out var magazine) && TryComp<MobItemUseComponent>(uid, out var use))
        {
            if (magazine
                && TryComp<MobInventoryComponent>(uid, out var comp)
                && comp.EarlyReload > 0f
                && _errands.MayRetry(uid, whitelist))
            {
                var fuller = new MobItemQuery(whitelist, MinRounds: (int) (Capacity(gun) * comp.EarlyReload));
                if (_items.TryFindItem((uid, use), fuller, out item, remember))
                    return true;

                _errands.ClearRetry(uid, whitelist);
            }

            if (_items.TryFindItem((uid, use), whitelist, true, out item, remember))
                return true;
        }

        // A bottomless mob's own gun is its ammo, a battery gun's too: the reload fills it back up.
        if (IsBottomless(uid, gun))
        {
            item = gun;
            return true;
        }

        return false;
    }

    /// <summary>Whether the mob carries ammo for the gun, worn or held, or never runs dry.</summary>
    public bool CarriesAmmo(EntityUid uid, EntityUid gun)
    {
        return TryGetAmmoWhitelist(gun, out var whitelist, out _) && _items.Carries(uid, whitelist) || IsBottomless(uid, gun);
    }

    /// <summary>
    /// Whether the mob never runs dry and the gun has a store a refill can fill: its own rounds, a revolver's
    /// cylinder, a battery or cell, the container it fires from, or its magazine slot, loaded or not.
    /// </summary>
    public bool IsBottomless(EntityUid uid, EntityUid gun)
    {
        if (CompOrNull<MobInventoryComponent>(uid)?.Bottomless != true)
            return false;

        if (HasComp<BallisticAmmoProviderComponent>(gun)
            || TryComp<RevolverAmmoProviderComponent>(gun, out var revolver) && revolver.FillPrototype != null)
            return true;

        if (FiresCharge(gun))
            return CanRecharge(gun);

        if (TryComp<ContainerAmmoProviderComponent>(gun, out var provider))
            return ContainerFill(uid, provider.ProviderUid ?? gun, provider) != null;

        if (!TryGetSlot(gun, MagazineSlot, out var slot))
            return false;

        return slot.Item is { } magazine
            ? HasComp<BallisticAmmoProviderComponent>(magazine) || CanRecharge(magazine)
            : FreshMagazine(uid, slot) != null;
    }

    /// <summary>
    /// Fills a bottomless mob's empty gun back to capacity: its own rounds or cylinder, its battery or cell, the
    /// container it fires from, or its magazine, a fresh one when the slot is empty. False when nothing went in.
    /// </summary>
    public bool RefillBottomless(EntityUid uid, EntityUid gun)
    {
        if (!IsBottomless(uid, gun))
            return false;

        // Spent shells still fill a pump gun's tube until they are racked out, and spent casings a revolver's chambers.
        ClearSpent(uid, gun);
        if (TryComp<BallisticAmmoProviderComponent>(gun, out var ballistic))
            return FillBallistic((gun, ballistic));

        if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
            return FillRevolver(gun, revolver);

        if (FiresCharge(gun))
            return Recharge(gun);

        if (TryComp<ContainerAmmoProviderComponent>(gun, out var provider))
            return FillContainer(uid, gun, provider);

        if (!TryGetSlot(gun, MagazineSlot, out var slot))
            return false;

        if (slot.Item is { } loaded)
            return FillMagazine(loaded);

        if (FreshMagazine(uid, slot) is not { } proto)
            return false;

        var magazine = SpawnAttachedTo(proto, Transform(gun).Coordinates);
        if (!_slots.TryInsert(gun, slot, magazine, null))
        {
            Del(magazine);
            return false;
        }

        FillMagazine(magazine);
        return true;
    }

    /// <summary>Tops up a magazine: its rounds, or the charge of a battery magazine.</summary>
    private bool FillMagazine(EntityUid magazine)
    {
        return TryComp<BallisticAmmoProviderComponent>(magazine, out var ballistic)
            ? FillBallistic((magazine, ballistic))
            : Recharge(magazine);
    }

    private bool FillBallistic(Entity<BallisticAmmoProviderComponent> holder)
    {
        var missing = holder.Comp.Capacity - holder.Comp.Container.ContainedEntities.Count;
        if (missing <= 0)
            return false;

        _gun.SetBallisticUnspawned(holder, missing);
        return true;
    }

    /// <summary>Loads every empty chamber of the cylinder with the revolver's own round, spawned when fired.</summary>
    private bool FillRevolver(EntityUid gun, RevolverAmmoProviderComponent revolver)
    {
        if (revolver.FillPrototype == null)
            return false;

        var filled = false;
        for (var i = 0; i < revolver.Capacity && i < revolver.Chambers.Length && i < revolver.AmmoSlots.Count; i++)
        {
            if (revolver.AmmoSlots[i] != null || revolver.Chambers[i] == true)
                continue;

            revolver.Chambers[i] = true;
            filled = true;
        }

        if (filled)
            Dirty(gun, revolver);
        return filled;
    }

    /// <summary>Puts one of what the gun fires back into its empty source container.</summary>
    private bool FillContainer(EntityUid uid, EntityUid gun, ContainerAmmoProviderComponent provider)
    {
        var owner = provider.ProviderUid ?? gun;
        if (!_container.TryGetContainer(owner, provider.Container, out var container)
            || container.ContainedEntities.Count > 0
            || ContainerFill(uid, owner, provider) is not { } proto)
            return false;

        var round = SpawnAttachedTo(proto, Transform(owner).Coordinates);
        if (_container.Insert(round, container))
            return true;

        Del(round);
        return false;
    }

    /// <summary>What refills a container the gun fires from: its slot's starting item, else the mob's kit ammo.</summary>
    private string? ContainerFill(EntityUid uid, EntityUid owner, ContainerAmmoProviderComponent provider)
    {
        return TryGetSlot(owner, provider.Container, out var slot) && slot.StartingItem is { } start ? start : KitAmmo(uid);
    }

    /// <summary>The magazine an empty slot takes: the one the gun came loaded with, else the mob's kit ammo.</summary>
    private string? FreshMagazine(EntityUid uid, ItemSlot slot)
    {
        return slot.StartingItem ?? KitAmmo(uid);
    }

    private string? KitAmmo(EntityUid uid)
    {
        return CompOrNull<MobInventoryComponent>(uid)?.Kit is { } kit && _proto.TryIndex(kit, out var proto)
            ? proto.Ammo?.Id
            : null;
    }

    /// <summary>Whether the gun fires charge from a battery or cell.</summary>
    private bool FiresCharge(EntityUid gun)
    {
        return HasComp<HitscanBatteryAmmoProviderComponent>(gun) || HasComp<ProjectileBatteryAmmoProviderComponent>(gun);
    }

    /// <summary>Whether the entity has a battery of its own, or a cell slot holding one or able to take its own.</summary>
    private bool CanRecharge(EntityUid uid)
    {
        if (HasComp<BatteryComponent>(uid))
            return true;

        return TryComp<PowerCellSlotComponent>(uid, out var cellSlot)
            && (_powerCell.TryGetBatteryFromSlot(uid, out _, cellSlot)
                || TryGetSlot(uid, cellSlot.CellSlotId, out var slot) && !slot.HasItem && slot.StartingItem != null);
    }

    /// <summary>Charges the entity's battery, or the cell in its slot, to full; an empty cell slot gets its own cell.</summary>
    private bool Recharge(EntityUid uid)
    {
        if (TryComp<BatteryComponent>(uid, out var battery))
            return ChargeFull(uid, battery);

        if (!TryComp<PowerCellSlotComponent>(uid, out var cellSlot))
            return false;

        if (_powerCell.TryGetBatteryFromSlot(uid, out var cell, out var cellBattery, cellSlot))
            return ChargeFull(cell.Value, cellBattery);

        if (!TryGetSlot(uid, cellSlot.CellSlotId, out var slot) || slot.HasItem || slot.StartingItem is not { } proto)
            return false;

        var fresh = SpawnAttachedTo(proto, Transform(uid).Coordinates);
        if (_slots.TryInsert(uid, slot, fresh, null))
        {
            if (TryComp<BatteryComponent>(fresh, out var freshBattery))
                ChargeFull(fresh, freshBattery);
            return true;
        }

        Del(fresh);
        return false;
    }

    private bool ChargeFull(EntityUid uid, BatteryComponent battery)
    {
        if (battery.CurrentCharge >= battery.MaxCharge)
            return false;

        _battery.SetCharge(uid, battery.MaxCharge, battery);
        return true;
    }

    /// <summary>
    /// Whether a calm mob holds something that is no weapon in its active hand, such as gauze, cuffs or a
    /// defibrillator. It is using that, so its weapons wait. A hostile ends it.
    /// </summary>
    public bool HandsBusy(EntityUid uid)
    {
        if (_hands.GetActiveItem(uid) is not { } active
            || HasComp<GunComponent>(active)
            || HasComp<MeleeWeaponComponent>(active))
            return false;

        return _senses.Sense(uid) is { Hostile: null };
    }

    /// <summary>
    /// True when the held gun isn't dry and is out of the active hand or can be wielded but isn't. A calm mob with
    /// something else in its active hand is using that, so its gun waits.
    /// </summary>
    public bool NeedsReady(EntityUid uid)
    {
        if (!TryGetHeldGun(uid, out var gun) || IsDry(uid))
            return false;

        if (HandsBusy(uid))
            return false;

        return _hands.GetActiveItem(uid) != gun
            || TryComp<WieldableComponent>(gun, out var wieldable)
            && !wieldable.Wielded
            && _wield.CanWield(gun, wieldable, uid, true);
    }

    /// <summary>True for an early reload, or an empty gun with ammo found once cover or the wait allows it.</summary>
    public bool CanReload(EntityUid uid)
    {
        if (!TryGetHeldGun(uid, out var gun))
            return false;

        var comp = CompOrNull<MobInventoryComponent>(uid);
        if (!IsEmpty(gun))
        {
            if (comp != null)
                comp.EmptySince = TimeSpan.Zero;

            return !HandsBusy(uid) && ReloadsEarly(uid, gun) && PositionAllowsReload(uid);
        }

        if (NeedsAmmo(gun) && !TryFindAmmo(uid, gun, out _))
            return false;

        if (comp == null)
            return PositionAllowsReload(uid);

        var now = _timing.CurTime;
        if (comp.EmptySince == TimeSpan.Zero)
            comp.EmptySince = now;

        return (now - comp.EmptySince).TotalSeconds >= comp.ReloadAnyway || PositionAllowsReload(uid);
    }

    /// <summary>True when the mob is due an early reload but its position doesn't allow it.</summary>
    public bool NeedsCoverToReload(EntityUid uid)
    {
        return TryGetHeldGun(uid, out var gun) && !IsEmpty(gun) && ReloadsEarly(uid, gun) && !PositionAllowsReload(uid);
    }

    /// <summary>True when the gun is low but not empty, fuller ammo is found and no ally is reloading.</summary>
    public bool ReloadsEarly(EntityUid uid, EntityUid gun)
    {
        if (!TryComp<MobInventoryComponent>(uid, out var comp) || comp.EarlyReload <= 0f || TryGetContainerSlot(gun, out _))
            return false;

        var capacity = Capacity(gun);
        var ammo = GetAmmo(gun);
        var share = _aim.IsBlocked(uid) ? MathF.Max(comp.EarlyReload, comp.BlockedReload) : comp.EarlyReload;
        if (ammo == 0 || ammo > capacity * share)
            return false;

        var now = _timing.CurTime;
        if (!TryFindAmmo(uid, gun, out var item)
            || item == gun
            || !TakesLooseRounds(gun) && GetAmmo(item) <= MathF.Max(ammo, capacity * comp.EarlyReload))
            return false;

        if (now >= comp.NextEarlyCheck)
        {
            comp.NextEarlyCheck = now + EarlyInterval;
            comp.EarlyClear = !_squad.AllyReloading(uid);
        }

        return comp.EarlyClear;
    }

    /// <summary>
    /// True when the held gun is out, doesn't recharge and no ammo or ammo box for it is found. With
    /// <paramref name="remember"/> false a failed search starts no cooldown, for readouts that must not change the AI.
    /// </summary>
    public bool IsDry(EntityUid uid, bool remember = true)
    {
        if (!TryGetHeldGun(uid, out var gun) || !NeedsAmmo(gun) || Recharges(gun))
            return false;

        // Carried ammo counts for a mob that can't go looking for more too.
        if (TryGetAmmoWhitelist(gun, out var whitelist, out _) && _items.Carries(uid, whitelist))
            return false;

        return !TryFindAmmo(uid, gun, out _, remember) && !TryFindRefill(uid, out _, out _, remember);
    }

    /// <summary>Finds an ammo box, carried or in sight, whose rounds fit the empty magazine in the held gun.</summary>
    public bool TryFindRefill(EntityUid uid, out EntityUid box, out EntityUid target, bool remember = true)
    {
        box = default;
        target = default;
        if (!TryGetHeldGun(uid, out var gun) && !(IsCalm(uid) && TryGetStowedGun(uid, out gun))
            || !TryComp<MobItemUseComponent>(uid, out var use)
            || !TryGetFillTarget((uid, use), gun, out target, out var rounds))
            return false;

        var magazine = TryGetSlot(gun, MagazineSlot, out var slot) ? slot.Whitelist : null;
        var query = new MobItemQuery(_boxes, AmmoFor: rounds, NotFor: magazine);
        return _items.TryFindItem((uid, use), query, out box, remember)
            && box != target;
    }

    /// <summary>What loose rounds go into for this gun, and the whitelist of those rounds.</summary>
    private bool TryGetFillTarget(
        Entity<MobItemUseComponent> ent,
        EntityUid gun,
        out EntityUid target,
        [NotNullWhen(true)] out EntityWhitelist? rounds)
    {
        target = gun;
        rounds = null;
        if (!TryGetSlot(gun, MagazineSlot, out var slot))
        {
            if (TryComp<BallisticAmmoProviderComponent>(gun, out var tube))
                rounds = tube.Whitelist;
            else if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
                rounds = revolver.Whitelist;

            return rounds != null && !IsFilled(gun) && TakesRounds(gun);
        }

        if (slot.Item is { } loaded && TryComp<BallisticAmmoProviderComponent>(loaded, out var ballistic))
        {
            target = loaded;
            rounds = ballistic.Whitelist;
            if (rounds != null && ballistic.Count < ballistic.Capacity)
                return true;
        }

        if (slot.Whitelist == null || !IsCalm(ent))
            return false;

        // The emptiest magazine the mob carries for the gun. Empty ones count here.
        _spares.Clear();
        _items.GetCarried(ent, new MobItemQuery(slot.Whitelist, MinRounds: -1), _spares);

        var least = int.MaxValue;
        foreach (var spare in _spares)
        {
            if (!TryComp<BallisticAmmoProviderComponent>(spare, out var magazine)
                || magazine.Whitelist == null
                || magazine.Count >= magazine.Capacity
                || magazine.Count >= least)
                continue;

            least = magazine.Count;
            target = spare;
            rounds = magazine.Whitelist;
        }

        return least != int.MaxValue && rounds != null;
    }

    /// <summary>The whitelist of the loose rounds the gun fires, from the gun or the magazine in it.</summary>
    private bool TryGetRounds(EntityUid gun, [NotNullWhen(true)] out EntityWhitelist? rounds)
    {
        rounds = null;
        if (TryGetSlot(gun, MagazineSlot, out var slot))
            rounds = CompOrNull<BallisticAmmoProviderComponent>(slot.Item)?.Whitelist;
        else if (TryComp<BallisticAmmoProviderComponent>(gun, out var tube))
            rounds = tube.Whitelist;
        else if (TryComp<RevolverAmmoProviderComponent>(gun, out var revolver))
            rounds = revolver.Whitelist;

        return rounds != null;
    }

    /// <summary>
    /// True when the gun holds as many live rounds as it takes. Spent ones are cleared before it is filled.
    /// </summary>
    private bool IsFilled(EntityUid gun)
    {
        return GetAmmo(gun) >= Capacity(gun);
    }

    /// <summary>True with no hostile, alert or threat.</summary>
    public bool IsCalm(EntityUid uid)
    {
        var now = _timing.CurTime;
        return !TryComp<MobSensesComponent>(uid, out var senses)
            || senses.Hostile == null && now >= senses.AlertUntil && now >= senses.ThreatUntil;
    }

    /// <summary>
    /// True when no ammo fits the gun, which is empty or as short of ammo as
    /// <see cref="MobInventoryComponent.RefillAt"/>, but an ammo box does and the position allows a reload.
    /// </summary>
    public bool CanRefill(EntityUid uid)
    {
        return TryGetHeldGun(uid, out var gun)
            && !HandsBusy(uid)
            && (IsEmpty(gun) || TryComp<MobInventoryComponent>(uid, out var comp) && GetAmmoState(uid) >= comp.RefillAt)
            && !TryFindAmmo(uid, gun, out _)
            && TryFindRefill(uid, out _, out _)
            && PositionAllowsReload(uid);
    }

    /// <summary>
    /// True when a mob with no fight on is short of ammo, or has put its dry gun away, and an ammo box fits. A
    /// failed search waits out the restock cooldown.
    /// </summary>
    public bool CanTopUp(EntityUid uid)
    {
        var now = _timing.CurTime;
        if (!TryComp<MobInventoryComponent>(uid, out var comp)
            || now < comp.NextTopUp
            || !IsCalm(uid)
            || HandsBusy(uid)
            || TryGetHeldGun(uid, out _) && GetAmmoState(uid) < MobAmmoState.Low)
            return false;

        if (TryFindRefill(uid, out _, out _))
            return true;

        comp.NextTopUp = now + comp.RestockCooldown;
        return false;
    }

    /// <summary>
    /// Takes a box in reach into a hand and uses it on the magazine or gun, which starts the box's own round by
    /// round transfer. False when the box can't be taken or the last transfer into this target moved no round.
    /// </summary>
    public bool StartRefill(Entity<MobInventoryComponent> ent, EntityUid box, EntityUid target)
    {
        if (!TakeInReach(ent, box, open: true))
            return false;

        if (HasComp<GunComponent>(target))
            ClearSpent(ent, target);

        var ammo = GetAmmo(target);
        if (ent.Comp.RefillTarget == target && ammo <= ent.Comp.RefillAmmo)
            return false;

        // The transfer needs the box in the active hand for as long as it runs.
        if (!_hands.IsHolding(ent.Owner, box, out var hand))
            return false;

        _hands.TrySetActiveHand(ent.Owner, hand.Name);
        ent.Comp.RefillTarget = target;
        ent.Comp.RefillAmmo = ammo;
        _interaction.InteractUsing(ent, box, target, Transform(ent).Coordinates, false, false);
        return true;
    }

    /// <summary>
    /// Ends a refill: the box goes into a bag or spare slot, the ammo is counted again and the gun readied.
    /// </summary>
    public void EndRefill(Entity<MobInventoryComponent> ent, EntityUid box)
    {
        ent.Comp.RefillTarget = null;
        ent.Comp.NextReserveCheck = TimeSpan.Zero;
        if (Exists(box) && _hands.IsHolding(ent.Owner, box))
            StowHeld(ent, box);

        if (TryGetHeldGun(ent, out var gun))
            Ready(ent, gun);
    }

    /// <summary>False only when the mob knows the threat's position, isn't rushed and isn't hidden from it.</summary>
    private bool PositionAllowsReload(EntityUid uid)
    {
        if (!TryComp<MobCoverComponent>(uid, out var cover)
            || _timing.CurTime < cover.NoCoverUntil
            || _senses.IsRushed(uid)
            || !_senses.TryGetThreatPosition(uid, out var threat))
            return true;

        return _cover.IsHidden(threat, _transform.GetMapCoordinates(uid), cover.Margin);
    }

    /// <summary>
    /// Picks up the ammo if in reach, loads the gun and stows any other magazine left in hand. False when no round
    /// went in; the ammo is then skipped for a while.
    /// </summary>
    public bool Load(Entity<MobInventoryComponent> ent, EntityUid gun, EntityUid item)
    {
        if (!TakeInReach(ent, item, open: false))
            return false;

        ClearSpent(ent, gun);
        var before = GetAmmo(gun);
        _interaction.InteractUsing(ent, item, gun, Transform(gun).Coordinates, false, false);

        foreach (var held in _hands.EnumerateHeld(ent.Owner).ToArray())
        {
            if (held != gun && HasComp<BallisticAmmoProviderComponent>(held))
                StowHeld(ent.Owner, held);
        }

        if (GetAmmo(gun) > before)
            return true;

        _items.Reject(ent, item);
        return false;
    }

    /// <summary>
    /// Takes the item into a hand unless already held. With <paramref name="open"/> its container is opened first.
    /// False when it is out of reach or someone else has it.
    /// </summary>
    private bool TakeInReach(Entity<MobInventoryComponent> ent, EntityUid item, bool open)
    {
        if (_hands.IsHolding(ent.Owner, item))
            return true;

        // Only the mob's own item or a loose one, never what someone else has picked up since it was planned.
        if (!_items.IsFree(ent, item)
            || (_transform.GetWorldPosition(item) - _transform.GetWorldPosition(ent)).Length() > ent.Comp.Reach
            || open && !_items.OpenFor(ent, item))
            return false;

        FreeHand(ent);
        Unstow(item);
        return _hands.TryPickupAnyHand(ent, item, false, animate: false);
    }

    /// <summary>How many rounds the gun or magazine takes.</summary>
    private int Capacity(EntityUid gun)
    {
        var count = new GetAmmoCountEvent();
        RaiseLocalEvent(gun, ref count);
        return count.Capacity;
    }

    private bool TakesRounds(EntityUid gun)
    {
        return !TryComp<RevolverAmmoProviderComponent>(gun, out var revolver)
            || !HasSpentCasing(revolver)
            || GetAmmo(gun) == 0;
    }
}

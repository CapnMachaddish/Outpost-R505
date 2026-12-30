using System.Diagnostics.CodeAnalysis;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Content.Shared._WG.Synthetics;
using Content.Shared.Emp;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server._WG.RaceSynth.EnergyCoil;

/// <summary>Giving the coil's charge to batteries: a machine person's cell, a tool, a suit, a loose cell or a weapon.</summary>
public sealed partial class WGEnergyCoilSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private TagSystem _tags = default!;

    private void InitializeGive()
    {
        SubscribeLocalEvent<WGCoilBodyComponent, WGCoilGiveDoAfterEvent>(OnGiven);
        SubscribeLocalEvent<WGCoilChargedComponent, PriceCalculationEvent>(OnChargedPrice);
        SubscribeLocalEvent<WGCoilChargedComponent, ChargeChangedEvent>(OnChargedUsed);
        Subs.BuiEvents<WGCoilBodyComponent>(WGChassisPanelUiKey.Key, subs => subs.Event<WGCoilToCellMessage>(OnToCellMessage));
    }

    private void OnToCellMessage(Entity<WGCoilBodyComponent> ent, ref WGCoilToCellMessage args)
    {
        if (args.Actor == ent.Owner)
            TryStartGive(ent, ent);
    }

    /// <summary>
    /// The battery a touch would fill: only one in an item, or in a person or cyborg. Nothing on a power grid is ever
    /// filled, so the coil can't feed a ship.
    /// </summary>
    private bool TryFindBattery(EntityUid target, [NotNullWhen(true)] out Entity<BatteryComponent>? battery)
    {
        battery = null;
        var person = HasComp<MobStateComponent>(target);
        if (!person && !HasComp<ItemComponent>(target))
            return false;

        if (_cells.TryGetBattery(target, out var organ))
            battery = organ;
        else if (TryComp(target, out BatteryComponent? own))
            battery = (target, own);
        else if (_powerCells.TryGetBatteryFromSlot(target, out var cell, out var cellBattery))
            battery = (cell.Value, cellBattery);
        else if (TryComp(target, out ModSuitComponent? suit))
            battery = _modSuits.GetBattery((target, suit));

        // Someone with no cell of their own, or a full one, is touched for the suit they wear.
        if (person && (battery is not { } found || IsFull(found)) && WornBattery(target) is { } worn)
            battery = worn;

        return battery is { } result && !HasComp<PowerNetworkBatteryComponent>(result);
    }

    private static bool IsFull(Entity<BatteryComponent> battery) => battery.Comp.CurrentCharge >= battery.Comp.MaxCharge;

    private Entity<BatteryComponent>? WornBattery(EntityUid wearer)
    {
        if (!TryComp(wearer, out InventoryComponent? inventory))
            return null;

        var ev = new FindInventoryBatteryEvent();
        _inventory.RelayEvent((wearer, inventory), ref ev);
        return ev.FoundBattery;
    }

    /// <summary>
    /// Whether a battery feeds a weapon: it is in one, or it was made for one. A gun's own cell or magazine counts as the gun
    /// does, in it or out of it. An ordinary power cell doesn't, though it fits some guns: any wall charger fills it.
    /// </summary>
    private bool IsWeapon(WGEnergyCoilComponent coil, EntityUid target, EntityUid battery)
    {
        if (HasComp<GunComponent>(target) || HasComp<StunbatonComponent>(target) ||
            HasComp<GunComponent>(battery) || HasComp<StunbatonComponent>(battery))
            return true;

        return (HasComp<HitscanBatteryAmmoProviderComponent>(battery) || HasComp<ProjectileBatteryAmmoProviderComponent>(battery)) &&
               !_tags.HasAnyTag(battery, coil.OrdinaryCells);
    }

    /// <summary>Starts to fill a battery by touch. False, with the reason shown, when nothing would go in.</summary>
    public bool TryStartGive(Entity<WGCoilBodyComponent> ent, EntityUid target)
    {
        if (_ready.Refuses(ent) || !TryGetCoil(ent, out var coil))
            return false;

        if (GiveRefusal(ent, coil, target) is { } refusal)
        {
            _ready.Tell(ent, refusal);
            return false;
        }

        if (!_doAfter.TryStartDoAfter(Touch(ent, target, coil.Comp.PullTime, new WGCoilGiveDoAfterEvent())))
            return false;

        if (target != ent.Owner && HasComp<MobStateComponent>(target))
            _popup.PopupEntity(Loc.GetString("wg-coil-give-other", ("user", Identity.Entity(ent, EntityManager))), target, target, PopupType.Medium);

        return true;
    }

    private LocId? GiveRefusal(Entity<WGCoilBodyComponent> ent, Entity<WGEnergyCoilComponent> coil, EntityUid target)
    {
        if (!TryFindBattery(target, out var battery))
            return "wg-coil-no-battery";

        if (coil.Comp.Charge <= 0f)
            return "wg-coil-empty";

        if (IsFull(battery.Value))
            return "wg-coil-battery-full";

        if (HasComp<EmpDisabledComponent>(battery.Value))
            return "wg-coil-battery-dead";

        return IsWeapon(coil, target, battery.Value) && _timing.CurTime < ent.Comp.NextWeapon ? "wg-coil-weapon-wait" : null;
    }

    private void OnGiven(Entity<WGCoilBodyComponent> ent, ref WGCoilGiveDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        if (_ready.Refuses(ent) || !TryGetCoil(ent, out var coil) || GiveRefusal(ent, coil, target) != null || !TryFindBattery(target, out var battery))
            return;

        var weapon = IsWeapon(coil, target, battery.Value);
        var share = weapon ? Math.Clamp(coil.Comp.WeaponShare, 0.01f, 1f) : 1f;
        var spent = MathF.Min(MathF.Min(coil.Comp.Charge, coil.Comp.Pull), (battery.Value.Comp.MaxCharge - battery.Value.Comp.CurrentCharge) / share);

        // Only what the battery really took is counted, and the coil pays at least that much.
        var before = battery.Value.Comp.CurrentCharge;
        var gained = _battery.ChangeCharge(battery.Value, _battery.WgFillAmount(battery.Value, spent * share), battery.Value.Comp);
        if (gained <= 0f)
            return;

        SetCharge(ent, coil, coil.Comp.Charge - gained / share);
        var given = EnsureComp<WGCoilChargedComponent>(battery.Value);
        given.Charge = MathF.Min(given.Charge, before) + gained;
        if (weapon)
            ent.Comp.NextWeapon = _timing.CurTime + coil.Comp.WeaponWait;

        _audio.PlayPvs(coil.Comp.FillSound, target);
        Report(ent, coil);
    }

    /// <summary>Charge that was used up is gone from the record too, so what an ordinary charger puts in later counts in full.</summary>
    private void OnChargedUsed(Entity<WGCoilChargedComponent> ent, ref ChargeChangedEvent args)
    {
        ent.Comp.Charge = MathF.Min(ent.Comp.Charge, args.Charge);
    }

    /// <summary>Takes the coil's share of the charge off the price, so filling cells by hand is no trade.</summary>
    private void OnChargedPrice(Entity<WGCoilChargedComponent> ent, ref PriceCalculationEvent args)
    {
        if (!args.Handled && TryComp(ent, out BatteryComponent? battery))
            args.Price -= MathF.Min(ent.Comp.Charge, battery.CurrentCharge) * battery.PricePerJoule;
    }
}
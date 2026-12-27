using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// The crew's side of numob's EVA (<see cref="MobEvaSystem"/>, which puts any mob on internals in bad air and walks it
/// to safe air, a spare tank or an air supply): void kits for posts with no air, a low tank that drops a job in bad air
/// or sends a crewman with a job to a spare, and which air supplies are the crew's and who keeps its post instead.
/// Runs on numob's air check (<see cref="MobEvaCheckEvent"/>).
/// </summary>
public sealed partial class WGCrewEvaSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MobEvaSystem _mobEva = default!;
    [Dependency] private MobEvaGearSystem _gear = default!;
    [Dependency] private WGCrewShipKitSystem _shipKit = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewComponent, MobEvaCheckEvent>(OnEvaCheck);
        SubscribeLocalEvent<WGCrewComponent, MobEvaRefillAttemptEvent>(OnRefillAttempt);
        SubscribeLocalEvent<WGCrewComponent, MobEvaSourceEvent>(OnSource);
    }

    /// <summary>The slots of a void kit, in the order they go on; its tank slot (MobEva.TankSlot) comes last.</summary>
    private static readonly string[] VoidKitSlots = { "outerClothing", "head", "mask" };

    /// <summary>
    /// Dresses a crewman for a post with no air: a pressure suit, helmet, mask and a tank that is kept full for as
    /// long as it wears it. What it wears in those slots is replaced, unless it already does the slot's job: a sealed
    /// hardsuit or a ship's suit it put on stays, and only what is missing is added.
    /// </summary>
    public void GiveVoidKit(EntityUid mob)
    {
        var fresh = !HasComp<WGCrewVoidKitComponent>(mob);
        var kit = EnsureComp<WGCrewVoidKitComponent>(mob);
        // Its faction's kit, where its profile names one.
        if (fresh && CompOrNull<WGCrewComponent>(mob)?.VoidKit is { } own)
            kit.Gear = own;
        // Dressed even when immune: the kit is what it is seen to wear for vacuum.
        // Asked only: a kit handed over in good air must not put it on internals.
        EnsureComp<MobEvaComponent>(mob);
        if ((_mobEva.IsImmune(mob) || !_mobEva.CanPrepare(mob)) && _prototypes.TryIndex(kit.Gear, out var gear))
        {
            var coordinates = Transform(mob).Coordinates;
            var tankSlot = Comp<MobEvaComponent>(mob).TankSlot;
            foreach (var slot in VoidKitSlots.Append(tankSlot))
            {
                if (!gear.Equipment.TryGetValue(slot, out var proto) || Serves(mob, slot))
                    continue;
                // What the tank slot held, such as a pistol in a pocket, is moved out of the way, never deleted.
                if (slot == tankSlot)
                    _shipKit.FreeSlot(mob, slot);
                else if (_inventory.TryGetSlotEntity(mob, slot, out var old) && _inventory.TryUnequip(mob, slot, silent: true, force: true))
                    QueueDel(old);
                var item = SpawnAttachedTo(proto, coordinates);
                if (!_inventory.TryEquip(mob, item, slot, silent: true, force: true))
                    QueueDel(item);
            }
            // A suit whose helmet is its own keeps its hat under it where it can, else the hat drops at its feet.
            if (!gear.Equipment.ContainsKey("head")
                && _inventory.TryGetSlotEntity(mob, "head", out var hat) && HasComp<ItemComponent>(hat)
                && !TuckHatUnderHelmet(mob))
                _inventory.TryUnequip(mob, "head", silent: true, force: true);
            FitSuitHelmet(mob);
        }
        TopUp(mob, kit);
        Prepare(mob);
    }

    /// <summary>
    /// Puts up the worn suit's own helmet with the suit's toggle action, as a player does from the hotbar, the suit
    /// keeping the hat under it. Only a suit with all its pieces down is toggled, as the toggle would otherwise lower
    /// them. False when the suit keeps no hat or the helmet didn't go on.
    /// </summary>
    public bool TuckHatUnderHelmet(EntityUid mob)
    {
        if (!_inventory.TryGetSlotEntity(mob, "outerClothing", out var suit)
            || !TryComp<ToggleableClothingComponent>(suit, out var toggleable)
            || !toggleable.ReplaceCurrentClothing
            || toggleable.Container is not { } container)
            return false;

        EntityUid? helmet = null;
        foreach (var (piece, slot) in toggleable.ClothingUids)
        {
            if (!container.Contains(piece))
                return false;
            if (slot == "head")
                helmet = piece;
        }

        if (helmet == null)
            return false;

        RaiseLocalEvent(suit.Value, new ToggleClothingEvent { Performer = mob });
        return _inventory.TryGetSlotEntity(mob, "head", out var worn) && worn == helmet;
    }

    /// <summary>Whether what the crewman wears in a void kit slot already does its job.</summary>
    private bool Serves(EntityUid mob, string slot)
    {
        if (!_inventory.TryGetSlotEntity(mob, slot, out var worn))
            return false;

        return slot switch
        {
            "outerClothing" => _gear.Does(mob, worn.Value, MobEvaPiece.Suit),
            "mask" => _gear.Does(mob, worn.Value, MobEvaPiece.Mask),
            _ when slot == CompOrNull<MobEvaComponent>(mob)?.TankSlot => _gear.Does(mob, worn.Value, MobEvaPiece.Tank),
            _ => false,
        };
    }

    /// <summary>
    /// Puts the worn suit's own helmet on, in place of a loose suit helmet or on a bare head. Gear names the helmet on
    /// its own, but a suit helmet is no item: knocked off with the head, it lay on the floor and couldn't be picked up.
    /// </summary>
    public void FitSuitHelmet(EntityUid mob)
    {
        _inventory.TryGetSlotEntity(mob, "head", out var loose);
        if (loose != null && HasComp<ItemComponent>(loose)
            || !_inventory.TryGetSlotEntity(mob, "outerClothing", out var suit)
            || !TryComp<ToggleableClothingComponent>(suit, out var toggleable))
            return;

        // A hood is up: the suit's own helmet stays, another garment's hood is lowered back into its coat.
        if (loose != null && TryComp<AttachedClothingComponent>(loose, out var hood))
        {
            if (hood.AttachedUid == suit || !_inventory.TryUnequip(mob, "head", silent: true, force: true))
                return;
            loose = null;
        }

        var container = toggleable.Container;
        var pieces = toggleable.ClothingUids;
        if (container == null)
            return;

        foreach (var (piece, slot) in pieces)
        {
            if (slot != "head" || !container.Contains(piece))
                continue;
            if (loose != null)
            {
                if (!_inventory.TryUnequip(mob, "head", silent: true, force: true))
                    return;
                QueueDel(loose);
            }
            _inventory.TryEquip(mob, piece, "head", silent: true, force: true);
            return;
        }
    }

    /// <summary>
    /// Refills what a void kit's tank has lost with the gas its wearer breathes; a tank of anything else is emptied
    /// first, as the kit's tank is always its own air.
    /// </summary>
    private void TopUp(EntityUid mob, WGCrewVoidKitComponent kit)
    {
        if (!TryComp<MobEvaComponent>(mob, out var eva) || !_inventory.TryGetSlotEntity(mob, eva.TankSlot, out var tank)
            || !TryComp<GasTankComponent>(tank, out var gas))
            return;
        var air = gas.Air;
        var breath = _mobEva.Breath(mob);
        if (air.Volume <= 0f)
            return;
        if (air.TotalMoles > 0f && !MobEvaSystem.IsBreathable(breath, air, Atmospherics.OneAtmosphere))
            air.Clear();
        if (air.Pressure >= kit.TankPressure * 0.9f)
            return;
        if (air.TotalMoles <= 0f)
            air.Temperature = Atmospherics.T20C;
        var missing = (kit.TankPressure - air.Pressure) * air.Volume / (Atmospherics.R * air.Temperature);
        air.AdjustMoles(BreathGas(breath), missing);
    }

    /// <summary>The first gas the body breathes, oxygen for a body that names none.</summary>
    private static Gas BreathGas(MobBreath breath)
    {
        for (var gas = 0; gas < Atmospherics.TotalNumberOfGases; gas++)
        {
            if (breath.BreathesGas(gas))
                return (Gas) gas;
        }

        return Gas.Oxygen;
    }

    /// <summary>Whether a crewman can work in bad air: immune to it, or ready on internals (numob's EVA, which it gets if it lacks it).</summary>
    public bool Prepare(EntityUid mob) => _mobEva.Prepare(mob, ensure: true);

    /// <summary>
    /// Before numob sees to its internals: a void kit's tank is kept full, a crewman who suits up when the air goes bad
    /// dresses, a low tank in bad air drops its job, and a low tank before a job sends it to a spare.
    /// </summary>
    private void OnEvaCheck(Entity<WGCrewComponent> ent, ref MobEvaCheckEvent args)
    {
        var uid = ent.Owner;
        if (TryComp<WGCrewVoidKitComponent>(uid, out var kit))
            TopUp(uid, kit);
        // The air itself: an immune crewman who suits up still dresses when it goes bad, as does one whose profile
        // gives it a kit of its own.
        if (!args.Breathable && (HasComp<WGCrewSuitUpComponent>(uid) || ent.Comp.VoidKit != null)
            && !HasComp<WGCrewVoidKitComponent>(uid))
            GiveVoidKit(uid);
        if (!TryComp<MobEvaComponent>(uid, out var eva) || !_mobEva.LowTank((uid, eva)))
            return;

        var work = EntityManager.System<WGCrewWorkSystem>();
        // Only a worker in bad air drops its job; in breathable air the work system ends one that needs the suit.
        if (!args.Breathable)
        {
            if (!_mobEva.Ready((uid, eva)))
                work.CancelWorker(uid);
        }
        else if (work.HasJob(uid) && !_mobEva.Refilling(uid))
            _mobEva.SeekSpare(uid);
    }

    /// <summary>Pilots and gunners keep their consoles rather than walk to fill a tank.</summary>
    private void OnRefillAttempt(Entity<WGCrewComponent> ent, ref MobEvaRefillAttemptEvent args)
    {
        if (ent.Comp.Duty is WGCrewDuties.Pilot or WGCrewDuties.Gunnery)
            args.Cancelled = true;
    }

    /// <summary>A crewman fills its tank only from its own ship's air supplies.</summary>
    private void OnSource(Entity<WGCrewComponent> ent, ref MobEvaSourceEvent args)
    {
        if (args.Stage == MobEvaStage.Refill && ent.Comp.Post?.EntityId is { } home && Transform(args.Source).GridUid != home)
            args.Cancelled = true;
    }
}

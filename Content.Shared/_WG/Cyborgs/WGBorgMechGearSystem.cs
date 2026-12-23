using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Stops a cyborg swinging or firing the mech equipment it carries. Its gripper takes the two-handed gear in one hand,
/// to fit it to a mech. Equipment fitted to a mech sits in the mech, so a cyborg pilot still fights with it.
/// </summary>
public sealed partial class WGBorgMechGearSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MechEquipmentComponent, AttemptMeleeEvent>(OnAttemptMelee);
        SubscribeLocalEvent<BorgChassisComponent, ShotAttemptedEvent>(OnShotAttempted);
    }

    private void OnAttemptMelee(Entity<MechEquipmentComponent> ent, ref AttemptMeleeEvent args)
    {
        // The event doesn't name the attacker.
        if (!CarriedByBorg(ent))
            return;

        args.Cancelled = true;
        args.Message = Loc.GetString("wg-borg-mech-gear-no-melee");
    }

    // Raised on the shooter after the gun, for shots and for executions.
    private void OnShotAttempted(Entity<BorgChassisComponent> ent, ref ShotAttemptedEvent args)
    {
        if (HasComp<MechEquipmentComponent>(args.Used) && CarriedByBorg(args.Used))
            args.Cancel();
    }

    private bool CarriedByBorg(EntityUid gear)
    {
        return _container.TryGetContainingContainer((gear, null, null), out var container) &&
               HasComp<BorgChassisComponent>(container.Owner);
    }
}

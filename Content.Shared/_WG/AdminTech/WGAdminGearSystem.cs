using Content.Shared.Administration;
using Content.Shared.Administration.Managers;
using Content.Shared.Examine;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;

namespace Content.Shared._WG.AdminTech;

/// <summary>Keeps administrative gear on its wearer and labels it on examine.</summary>
public sealed partial class WGAdminGearSystem : EntitySystem
{
    [Dependency] private ISharedAdminManager _admin = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAdminGearComponent, BeingUnequippedAttemptEvent>(OnUnequipAttempt);
        SubscribeLocalEvent<BeingUnequippedAttemptEvent>(OnAnyUnequipAttempt);
        SubscribeLocalEvent<WGAdminGearComponent, ExaminedEvent>(OnExamined);
    }

    private void OnUnequipAttempt(Entity<WGAdminGearComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        if (ent.Comp.Locked)
            Refuse(args);
    }

    /// <summary>
    /// Taking a piece off drops what is worn in the slots that depend on it, so locked gear in one of those keeps the
    /// piece on as well.
    /// </summary>
    private void OnAnyUnequipAttempt(BeingUnequippedAttemptEvent args)
    {
        if (args.Unequipee == args.UnEquipTarget || !_inventory.TryGetSlots(args.UnEquipTarget, out var slots))
            return;

        foreach (var slot in slots)
        {
            if (slot.DependsOn == args.Slot
                && _inventory.TryGetSlotEntity(args.UnEquipTarget, slot.Name, out var worn)
                && TryComp<WGAdminGearComponent>(worn, out var gear)
                && gear.Locked)
            {
                Refuse(args);
                return;
            }
        }
    }

    /// <summary>Refuses anyone but the wearer and admins.</summary>
    private void Refuse(BeingUnequippedAttemptEvent args)
    {
        if (args.Cancelled || args.Unequipee == args.UnEquipTarget || _admin.HasAdminFlag(args.Unequipee, AdminFlags.Admin))
            return;

        args.Reason = "wg-admin-gear-strip-blocked";
        args.Cancel();
    }

    private void OnExamined(Entity<WGAdminGearComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-admin-gear-examine"));
    }
}

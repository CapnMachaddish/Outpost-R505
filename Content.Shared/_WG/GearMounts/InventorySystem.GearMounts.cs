using System.Linq;
using Content.Shared._WG.GearMounts;
using Robust.Shared.Containers;

namespace Content.Shared.Inventory;

public abstract partial class InventorySystem
{
    /// <summary>Columns of the inventory and stripping windows a mount's slot is put in.</summary>
    private const int WgMountColumns = 4;

    /// <summary>Makes a body's mount slots be these, after its template's.</summary>
    /// <param name="own">Whether what they hold is decided here: what no longer has a slot is dropped.</param>
    public void WgSetMountSlots(EntityUid uid, List<WGGearMount> mounts, bool own)
    {
        if (!TryComp<InventoryComponent>(uid, out var inv) || inv.LifeStage < ComponentLifeStage.Initialized)
            return;

        var removed = new List<string>();
        foreach (var old in inv.WgMountSlots)
        {
            if (mounts.Exists(mount => mount.Slot == old.Name))
                continue;

            removed.Add(old.Name);
            if (own)
                TryUnequip(uid, old.Name, silent: true, force: true, inventory: inv);
        }

        var count = inv.Slots.Length - inv.WgMountSlots.Length;
        var slots = inv.Slots.Take(count).ToList();
        var containers = inv.Containers.Take(count).ToList();
        foreach (var mount in mounts)
        {
            if (!_prototypeManager.TryIndex(mount.Type, out var type))
                continue;

            var label = Loc.GetString(type.Name);
            if (mount.PartName.Length > 0)
                label = Loc.GetString("wg-gear-mount-slot", ("mount", label), ("part", mount.PartName));

            slots.Add(SlotDefinition.WgMount(mount.Slot, label,
                type,
                WgFreeCell(slots, slot => slot.SlotGroup == "Default" ? slot.UIWindowPosition : null, WgToggleCell),
                WgFreeCell(slots, slot => slot.StrippingWindowPos)));
            var container = _containerSystem.EnsureContainer<ContainerSlot>(uid, mount.Slot);
            container.OccludesLight = false;
            containers.Add(container);
        }

        inv.WgMountSlots = slots.Skip(count).ToArray();
        inv.Slots = slots.ToArray();
        inv.Containers = containers.ToArray();
        if (own)
        {
            foreach (var name in removed)
            {
                if (_containerSystem.TryGetContainer(uid, name, out var container))
                    _containerSystem.ShutdownContainer(container);
            }
        }

        WgMountSlotsChanged((uid, inv), removed);
    }

    /// <summary>The inventory window's cell under the button that opens and closes it, which no slot may take.</summary>
    public static readonly Vector2i WgToggleCell = Vector2i.Zero;

    /// <summary>The first cell of a window no slot is in, other than <paramref name="taken"/>.</summary>
    private static Vector2i WgFreeCell(List<SlotDefinition> slots, Func<SlotDefinition, Vector2i?> cellOf, Vector2i? taken = null)
    {
        for (var i = 0; ; i++)
        {
            var cell = new Vector2i(i % WgMountColumns, i / WgMountColumns);
            if (cell != taken && !slots.Exists(slot => cellOf(slot) == cell))
                return cell;
        }
    }

    /// <summary>A template's slots and the body's mounts, for where an inventory's slots are read from its template again.</summary>
    private static SlotDefinition[] WgWithMounts(InventoryComponent inv, SlotDefinition[] template)
    {
        return inv.WgMountSlots.Length == 0 ? template : template.Concat(inv.WgMountSlots).ToArray();
    }

    protected virtual void WgMountSlotsChanged(Entity<InventoryComponent> ent, List<string> removed)
    {
    }
}

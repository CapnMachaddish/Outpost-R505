using Content.Shared._Goobstation.Clothing.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;

namespace Content.Shared._Goobstation.Clothing.Systems;

/// <summary>Keeps a granted component on the wearer while any clothing they have on grants it.</summary>
public sealed partial class ClothingGrantingSystem
{
    [Dependency] private InventorySystem _wgInventory = default!;

    /// <summary>
    /// Hands a grant over to other clothing worn in its own slot that grants the same component, which then takes it
    /// back when it comes off. False when the wearer has none on.
    /// </summary>
    private bool WgPassOn(EntityUid wearer, EntityUid from, string name)
    {
        var slots = _wgInventory.GetSlotEnumerator(wearer);
        while (slots.NextItem(out var item, out var slot))
        {
            if (item == from
                || !TryComp<ClothingGrantComponentComponent>(item, out var grant)
                || !grant.Components.ContainsKey(name)
                || !TryComp<ClothingComponent>(item, out var clothing)
                || !clothing.Slots.HasFlag(slot.SlotFlags))
            {
                continue;
            }

            grant.Active[name] = true;
            return true;
        }

        return false;
    }
}

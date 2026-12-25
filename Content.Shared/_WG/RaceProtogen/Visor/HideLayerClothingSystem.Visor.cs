using Content.Shared.Inventory;

namespace Content.Shared.Clothing.EntitySystems;

public sealed partial class HideLayerClothingSystem
{
    [Dependency] private InventorySystem _wgVisorInventory = default!;

    /// <summary>
    /// Has what a body wears over its face hide its layers anew, for a visor that came or went since it was put on. A character
    /// is dressed before its looks are loaded.
    /// </summary>
    public void WgHideAgain(EntityUid uid)
    {
        var worn = _wgVisorInventory.GetSlotEnumerator(uid, SlotFlags.HEAD | SlotFlags.MASK);
        var items = new List<EntityUid>();
        while (worn.NextItem(out var item))
        {
            items.Add(item);
        }

        foreach (var hide in new[] { false, true })
        {
            foreach (var item in items)
            {
                if (HasComp<Components.HideLayerClothingComponent>(item))
                    SetLayerVisibility(item, uid, hide);
            }
        }
    }
}

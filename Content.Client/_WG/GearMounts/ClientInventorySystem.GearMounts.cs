using System.Linq;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Client.GameObjects;

namespace Content.Client.Inventory;

public sealed partial class ClientInventorySystem
{
    [Dependency] private SpriteSystem _wgSprite = default!;

    /// <summary>Has the slot buttons and the sprite follow a body's mounts.</summary>
    protected override void WgMountSlotsChanged(Entity<InventoryComponent> ent, List<string> removed)
    {
        base.WgMountSlotsChanged(ent, removed);
        if (!TryComp<InventorySlotsComponent>(ent, out var slots))
            return;

        foreach (var name in removed)
        {
            // What is queued about the slot would look for its data.
            var queued = _equipEventsQueue.ToArray();
            _equipEventsQueue.Clear();
            foreach (var (comp, args) in queued)
            {
                var slot = (args as EquippedEventBase)?.Slot ?? (args as UnequippedEventBase)?.Slot;
                if (comp != slots || slot != name)
                    _equipEventsQueue.Enqueue((comp, args));
            }

            slots.SlotData.Remove(name);
            if (!slots.VisualLayerKeys.Remove(name, out var layers))
                continue;

            foreach (var layer in layers)
            {
                _wgSprite.RemoveLayer(ent.Owner, layer, false);
            }
        }

        foreach (var slot in ent.Comp.WgMountSlots)
        {
            TryGetSlotContainer(ent, slot.Name, out var container, out _, ent.Comp);
            slots.SlotData[slot.Name] = new SlotData(slot, container);
        }

        _clothingVisualsSystem.InitClothing(ent, ent.Comp);
        if (ent.Owner == _playerManager.LocalEntity)
            ReloadInventory(slots);
    }
}

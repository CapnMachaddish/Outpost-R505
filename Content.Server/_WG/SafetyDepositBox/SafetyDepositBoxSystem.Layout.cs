using System.IO;
using Content.Shared.Item;
using Content.Shared.Storage;

namespace Content.Server._WG.SafetyDepositBox;

// Keeps a stored box's layout, so what fit on deposit fits again on withdrawal.
public sealed partial class SafetyDepositBoxSystem
{
    [Dependency] private SharedItemSystem _item = default!;

    /// <summary>
    /// Serializes an item with its place in the box's grid.
    /// </summary>
    private string SaveStoredItem(EntityUid item, StorageComponent storage)
    {
        var located = storage.StoredItems.TryGetValue(item, out var location);
        if (located)
            EnsureComp<SafetyDepositSlotComponent>(item).Location = location;

        try
        {
            using var writer = new StringWriter();
            _loader.TrySaveEntity(item, writer);
            return writer.ToString();
        }
        finally
        {
            if (located)
                RemComp<SafetyDepositSlotComponent>(item);
        }
    }

    /// <summary>
    /// Puts withdrawn items into the box: first each in the place it was saved in, then the rest, largest first, wherever
    /// they fit. Whatever doesn't go in is put down beside the box. Returns how many were put down.
    /// </summary>
    private int PutBackStoredItems(EntityUid player, Guid boxId, EntityUid boxEntity, StorageComponent storage,
        List<EntityUid> items)
    {
        var refused = 0;
        var unplaced = new List<EntityUid>();
        foreach (var item in items)
        {
            if (TryComp<SafetyDepositSlotComponent>(item, out var slot))
            {
                var location = slot.Location;
                RemComp<SafetyDepositSlotComponent>(item);
                if (_storage.InsertAt((boxEntity, storage), item, location, out _, playSound: false, stackAutomatically: false))
                    continue;
            }

            unplaced.Add(item);
        }

        // Boxes saved before places were kept: the biggest go first, so the small ones don't break up the room they need.
        unplaced.Sort((a, b) => ItemArea(b).CompareTo(ItemArea(a)));
        foreach (var item in unplaced)
        {
            if (_storage.Insert(boxEntity, item, out _, storageComp: storage, playSound: false))
                continue;

            DropRefusedItem(player, boxId, boxEntity, item);
            refused++;
        }

        return refused;
    }

    private int ItemArea(EntityUid item)
    {
        if (!TryComp<ItemComponent>(item, out var comp))
            return 0;

        var area = 0;
        // Shape boxes are inclusive, so 0,0,0,0 is one cell.
        foreach (var box in _item.GetItemShape(comp))
            area += (box.Width + 1) * (box.Height + 1);

        return area;
    }
}

using Content.Shared.Inventory;
using Content.Shared.Storage;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared.Station;

public abstract partial class SharedStationSpawningSystem
{
    /// <summary>
    /// Starting gear meant for a slot that has no storage, such as a modsuit worn on the back.
    /// </summary>
    private void WgStoreElsewhere(EntityUid entity, List<EntProtoId> entProtos, MapCoordinates coords)
    {
        foreach (var entProto in entProtos)
        {
            var item = Spawn(entProto, coords);
            WgSpawned.Add(item);
            WgStoreElsewhere(entity, item);
        }
    }

    /// <summary>
    /// A starting item its own slot can't store, such as a sword too large for a modsuit's compact storage: it goes into
    /// the first worn storage that takes it, else into a hand, else at the feet.
    /// </summary>
    private void WgStoreElsewhere(EntityUid entity, EntityUid item)
    {
        if (!WgInsertIntoWornStorage(entity, item))
            _handsSystem.PickupOrDrop(entity, item, checkActionBlocker: false);
    }

    private bool WgInsertIntoWornStorage(EntityUid entity, EntityUid item)
    {
        var slots = InventorySystem.GetSlotEnumerator(entity);
        while (slots.NextItem(out var worn))
        {
            if (_storageQuery.TryComp(worn, out var storage)
                && _storage.Insert(worn, item, out _, storageComp: storage, playSound: false))
                return true;
        }

        return false;
    }
}

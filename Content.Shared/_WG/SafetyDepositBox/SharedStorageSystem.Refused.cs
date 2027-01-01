using Content.Shared._WG.SafetyDepositBox;

namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedStorageSystem
{
    /// <summary>What a storage says about an item it won't take, or null if it has nothing of its own to say.</summary>
    public string? WGRefusalMessage(EntityUid storage, EntityUid item)
    {
        var ev = new WGStorageRefusedEvent(item);
        RaiseLocalEvent(storage, ref ev);
        return ev.Message;
    }
}

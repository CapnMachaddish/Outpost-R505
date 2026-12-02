namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>
    /// A revolver's slots for its network state, with a round deleted while in its slot sent as empty. State is built in
    /// parallel, so the slot itself is left for the revolver's own code to clear.
    /// </summary>
    private List<NetEntity?> WGNetAmmoSlots(List<EntityUid?> slots)
    {
        var net = new List<NetEntity?>(slots.Count);
        foreach (var slot in slots)
        {
            net.Add(slot is { } uid && !Deleted(uid) ? GetNetEntity(uid) : null);
        }

        return net;
    }
}

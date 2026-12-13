using Content.Shared._WG.Weapons.Ranged.Events;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>
    /// Server: tells the user's client to redraw the gun's ammo counter after a shot it didn't predict. The client
    /// only redraws on its own predicted shots, so a server-only shot otherwise leaves the old count on screen.
    /// </summary>
    public void RefreshUnpredictedAmmo(EntityUid gun, EntityUid? user)
    {
        if (!_netManager.IsServer || user is not { } shooter)
            return;

        RaiseNetworkEvent(new WGAmmoCounterRefreshEvent(GetNetEntity(gun)), shooter);
    }
}

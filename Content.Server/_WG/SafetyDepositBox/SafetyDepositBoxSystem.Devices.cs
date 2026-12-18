using Content.Server.DeviceNetwork.Systems;

namespace Content.Server._WG.SafetyDepositBox;

public sealed partial class SafetyDepositBoxSystem
{
    [Dependency] private DeviceNetworkSystem _deviceNetwork = default!;

    /// <summary>
    /// Puts a withdrawn item and its contents back on their device networks. Devices join on map init, which a loaded
    /// item has already had, so a stored crew monitor never heard from the server again.
    /// </summary>
    private void ReconnectDevices(EntityUid item)
    {
        _deviceNetwork.ReinitLoadedDevice(item);

        var children = Transform(item).ChildEnumerator;
        while (children.MoveNext(out var child))
            ReconnectDevices(child);
    }
}

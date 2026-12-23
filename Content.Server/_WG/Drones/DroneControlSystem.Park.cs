using Content.Server._WG.Drones;
using Content.Shared._Crescent.DroneControl;
using Content.Shared._WG.Drones;
using Content.Shared.DeviceNetwork;

namespace Content.Server._Crescent.DroneControl;

public sealed partial class DroneControlSystem
{
    [Dependency] private WGDroneParkSystem _wgPark = default!;

    private void WgInitializePark()
    {
        SubscribeLocalEvent<DroneControlConsoleComponent, WGDroneParkMessage>(OnWgParkMsg);
    }

    /// <summary>Sends the Park order to the selected drones, wherever they are: it names no place to be in range of.</summary>
    private void OnWgParkMsg(Entity<DroneControlConsoleComponent> ent, ref WGDroneParkMessage args)
    {
        SendToSelected(ent, args.SelectedDrones, new NetworkPayload { [DeviceNetworkConstants.Command] = WGDroneParkMessage.Command });
    }
}
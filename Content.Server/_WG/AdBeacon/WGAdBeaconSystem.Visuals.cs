using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AdBeacon;
using Content.Shared.Power;

namespace Content.Server._WG.AdBeacon;

/// <summary>What a beacon's screen shows.</summary>
public sealed partial class WGAdBeaconSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private readonly HashSet<EntityUid> _sending = new();

    private void InitializeVisuals()
    {
        SubscribeLocalEvent<WGAdBeaconComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnPowerChanged(Entity<WGAdBeaconComponent> beacon, ref PowerChangedEvent args)
    {
        UpdateScreen(beacon);
    }

    /// <summary>Updates every screen. A beacon that just sent an advert shows that until the next check.</summary>
    private void UpdateScreens()
    {
        var query = AllEntityQuery<WGAdBeaconComponent>();
        while (query.MoveNext(out var uid, out var beacon))
        {
            UpdateScreen((uid, beacon));
        }

        _sending.Clear();
    }

    private void UpdateScreen(Entity<WGAdBeaconComponent> beacon)
    {
        _appearance.SetData(beacon, WGAdBeaconVisuals.Screen, GetScreen(beacon));
    }

    private WGAdBeaconScreen GetScreen(Entity<WGAdBeaconComponent> beacon)
    {
        if (!this.IsPowered(beacon, EntityManager))
            return WGAdBeaconScreen.NoPower;

        if (beacon.Comp.Enabled && _sending.Contains(beacon))
            return WGAdBeaconScreen.Sending;

        return GetStatus(beacon) switch
        {
            WGAdBeaconStatus.On => WGAdBeaconScreen.On,
            WGAdBeaconStatus.OutOfFunds => WGAdBeaconScreen.OutOfFunds,
            _ => WGAdBeaconScreen.Off,
        };
    }
}

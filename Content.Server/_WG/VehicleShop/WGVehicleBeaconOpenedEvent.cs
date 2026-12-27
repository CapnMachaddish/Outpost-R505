namespace Content.Server._WG.VehicleShop;

/// <summary>Raised on a vehicle beacon as it opens into its vehicle, so what was on the beacon can carry over, such as a loan.</summary>
[ByRefEvent]
public readonly record struct WGVehicleBeaconOpenedEvent(EntityUid Vehicle);

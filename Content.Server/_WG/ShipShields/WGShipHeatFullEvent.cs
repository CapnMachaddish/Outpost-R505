namespace Content.Server._WG.ShipShields;

/// <summary>
/// Broadcast each time a ship is heated past what it holds, with the heat it couldn't take. Raised from inside the heat
/// code, so handlers only note it and act later.
/// </summary>
[ByRefEvent]
public readonly record struct WGShipHeatFullEvent(EntityUid Grid, float Excess);

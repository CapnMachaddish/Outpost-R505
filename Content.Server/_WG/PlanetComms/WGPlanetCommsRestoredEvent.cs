namespace Content.Server._WG.PlanetComms;

/// <summary>Raised broadcast when a wrecked mass transceiver is repaired: the ground of its world and who repaired it.</summary>
public readonly record struct WGPlanetCommsRestoredEvent(EntityUid Ground, EntityUid? Actor);

namespace Content.Server._WG.Shipyard;

/// <summary>
/// Raised before a ship is copied for resale, on a hull that is deleted afterwards. A system deletes here what must not
/// come back with the copy.
/// </summary>
[ByRefEvent]
public readonly record struct WGHullCopyEvent(EntityUid Grid);

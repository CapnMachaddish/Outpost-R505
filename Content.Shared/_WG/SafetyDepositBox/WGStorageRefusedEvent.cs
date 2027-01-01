namespace Content.Shared._WG.SafetyDepositBox;

/// <summary>Raised on a storage that didn't take an item, for a popup that says why.</summary>
[ByRefEvent]
public record struct WGStorageRefusedEvent(EntityUid Item, string? Message = null);

namespace Content.Server._WG.Underground;

/// <summary>A trader with a private contact or a standing-gated order.</summary>
[RegisterComponent]
public sealed partial class WGHollowContactComponent : Component;

/// <summary>Provides the backroom signing verb separately from public contract boards.</summary>
[RegisterComponent]
public sealed partial class WGHollowLedgerComponent : Component;

/// <summary>Applies Rook's standing requirements to the Grail's local copy of the uplink catalogue.</summary>
[RegisterComponent]
public sealed partial class WGHollowVendorComponent : Component;

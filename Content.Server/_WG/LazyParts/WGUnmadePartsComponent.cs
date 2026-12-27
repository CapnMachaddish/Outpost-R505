namespace Content.Server._WG.LazyParts;

/// <summary>
/// The board and stock parts of this machine were never made. They follow from its board prototype and part overrides,
/// and are made as soon as something asks. Saved with a ship, so it still has them after loading.
/// </summary>
[RegisterComponent]
public sealed partial class WGUnmadePartsComponent : Component;

namespace Content.Server._WG.ShipCondition;

/// <summary>
/// Marks a part on a ship's repair record that still exists but isn't bolted down aboard, so that the ship is read again
/// once the part moves or is gone.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGShipPartAwayComponent : Component
{
    /// <summary>The ships whose last reading found the part away.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Ships = new();
}

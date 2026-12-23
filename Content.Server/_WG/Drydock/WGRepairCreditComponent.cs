namespace Content.Server._WG.Drydock;

/// <summary>
/// A card holding thalers of repairs to one ship. Not a repair voucher: a card that lost its value or its ship, as one saved
/// and loaded apart from the ship does, is worth nothing.
/// </summary>
[RegisterComponent]
public sealed partial class WGRepairCreditComponent : Component
{
    /// <summary>Thalers of repairs left on it.</summary>
    [DataField]
    public int Value;

    /// <summary>The only ship it repairs.</summary>
    [DataField]
    public EntityUid? Ship;

    /// <summary>The ship's name when it was issued, for examining.</summary>
    [DataField]
    public string? ShipName;
}

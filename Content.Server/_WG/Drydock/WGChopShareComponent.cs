namespace Content.Server._WG.Drydock;

/// <summary>A ship's chop-shop account: what a hull or a piece of it may claim of the ship's pay, and what was paid already.</summary>
[RegisterComponent]
public sealed partial class WGChopShareComponent : Component
{
    /// <summary>Share of the whole ship's pay. The shares of a ship's hull and pieces never add up to more than 1.</summary>
    [ViewVariables]
    public double Share = 1.0;

    /// <summary>What the whole ship was worth when this piece split off; null on the hull itself.</summary>
    [ViewVariables]
    public int? Value;

    /// <summary>The hull this piece came from, which gets its share back if the piece is lost; null on the hull itself.</summary>
    [ViewVariables]
    public EntityUid? Hull;

    /// <summary>Thalers chop shops have paid for this hull and its pieces, which a shipyard takes off what it pays for the ship.</summary>
    [ViewVariables]
    public int Paid;

    /// <summary>What the owner paid a used lot for the ship, which is then the most it is worth to a chop shop.</summary>
    [ViewVariables]
    public int? LotPrice;
}

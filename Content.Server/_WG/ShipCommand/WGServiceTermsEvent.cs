using Content.Shared._WG.ShipCommand;

namespace Content.Server._WG.ShipCommand;

/// <summary>Raised off a commanded ship when a service prices or serves a customer, to set a multiplier or refuse.</summary>
[ByRefEvent]
public record struct WGServiceTermsEvent(EntityUid Service, EntityUid Customer, WGShipServiceKind Kind)
{
    /// <summary>The multiplier on the price: below 1 a discount, above 1 a surcharge.</summary>
    public float Multiplier = 1f;

    /// <summary>What set the multiplier, in words, for the log and the customer.</summary>
    public string? Rule;

    /// <summary>Why the customer is turned away, in words, if they are.</summary>
    public string? Refusal;

    /// <summary>The usual price being quoted; 0 when only asking whether to serve.</summary>
    public int BasePrice;

    /// <summary>What the customer holds that set the price and is spent once they pay, such as a shop chit.</summary>
    public EntityUid? Spent;

    /// <summary>The prototypes of the goods being priced together, or null for a service such as refuelling.</summary>
    public IReadOnlyCollection<string>? Goods;
}

/// <summary>Raised after a customer paid off a commanded ship, so whatever lowered the price can be spent.</summary>
[ByRefEvent]
public readonly record struct WGServiceChargedEvent(EntityUid Service, EntityUid Customer, WGShipServiceKind Kind, int BasePrice, int Charged)
{
    /// <summary>The prototypes of the goods that were bought together, or null for a service such as refuelling.</summary>
    public IReadOnlyCollection<string>? Goods { get; init; }
}

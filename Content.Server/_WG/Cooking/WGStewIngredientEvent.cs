namespace Content.Server._WG.Cooking;

/// <summary>
/// Raised for something that a stew of several ingredients asks for, before a pot takes it. Cancelled, the pot treats it
/// as no ingredient at all.
/// </summary>
[ByRefEvent]
public record struct WGStewIngredientEvent(EntityUid Item)
{
    public bool Cancelled;

    /// <summary>What to tell the cook about it, as a loc id with an item. Null leaves the item to whatever else it is for.</summary>
    public string? Reason;
}

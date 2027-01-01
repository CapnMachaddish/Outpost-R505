namespace Content.Server._WG.Reckoning;

/// <summary>A dated line on an ID card, such as the year a marine mustered, shown when the card is examined closely.</summary>
[RegisterComponent]
public sealed partial class WGIdLineComponent : Component
{
    [DataField(required: true)]
    public LocId Line;

    [DataField]
    public int Year;
}

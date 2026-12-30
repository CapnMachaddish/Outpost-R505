namespace Content.Server._WG.TradeGoods.Components;

/// <summary>A temporary look at the hidden markets for someone outside the underground companies.</summary>
[RegisterComponent]
public sealed partial class WGUndergroundLookComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

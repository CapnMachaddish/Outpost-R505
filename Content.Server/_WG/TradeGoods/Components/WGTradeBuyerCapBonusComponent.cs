namespace Content.Server._WG.TradeGoods.Components;

/// <summary>An import licence: lets its holder take more crates of the capped goods from each station's vendors until it runs out.</summary>
[RegisterComponent]
public sealed partial class WGTradeBuyerCapBonusComponent : Component
{
    [ViewVariables]
    public int Extra;

    [ViewVariables]
    public TimeSpan Until;
}

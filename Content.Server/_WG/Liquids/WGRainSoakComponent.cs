namespace Content.Server._WG.Liquids;

/// <summary>On a dehydrated item being rained on, until it swells up or gets under cover.</summary>
[RegisterComponent, Access(typeof(WGRainSoakSystem))]
public sealed partial class WGRainSoakComponent : Component
{
    /// <summary>When the rain first reached it.</summary>
    [ViewVariables]
    public TimeSpan Since;
}

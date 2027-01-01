namespace Content.Shared.Nutrition;

public sealed partial class FlavorPrototype
{
    /// <summary>The taste of an adult drink, which someone with Adult content off tastes as a plain one.</summary>
    [DataField]
    public bool WgAdult { get; private set; }
}

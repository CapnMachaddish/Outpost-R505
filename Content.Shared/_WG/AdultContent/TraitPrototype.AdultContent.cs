namespace Content.Shared.Traits;

public sealed partial class TraitPrototype
{
    /// <summary>An adult trait: not listed for, and not applied to, a player with Adult content off.</summary>
    [DataField]
    public bool WgAdult { get; private set; }
}

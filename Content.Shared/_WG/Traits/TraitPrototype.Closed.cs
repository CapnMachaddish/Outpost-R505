namespace Content.Shared.Traits;

public sealed partial class TraitPrototype
{
    /// <summary>
    /// Set on a trait whose <see cref="SpeciesBlacklist"/> gained a species after characters were saved with it. They keep
    /// it until their player next opens them in the character creator, which takes it off and shows this text as the reason.
    /// </summary>
    [DataField]
    public LocId? SpeciesLostReason { get; private set; }

    /// <summary>Whether the trait is only there for the characters that still have it: the character creator doesn't list it.</summary>
    [DataField]
    public bool Retired { get; private set; }
}

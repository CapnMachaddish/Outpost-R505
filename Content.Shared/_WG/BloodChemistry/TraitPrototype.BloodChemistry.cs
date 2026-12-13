namespace Content.Shared.Traits;

public sealed partial class TraitPrototype
{
    /// <summary>A trait that needs the species' own blood: a character with it can't pick another blood chemistry.</summary>
    [DataField]
    public bool NativeBloodOnly;
}

using Content.Shared._WG.Biotype;

namespace Content.Shared.Traits;

public sealed partial class TraitPrototype
{
    /// <summary>Biotypes that can't take this trait, whatever the species: a machine body has no blood to thin.</summary>
    [DataField]
    public HashSet<WGBiotype> BiotypeBlacklist { get; private set; } = new();

    /// <summary>
    /// Set on a trait whose <see cref="BiotypeBlacklist"/> came after characters were saved with it. They keep it until
    /// their player next opens them in the character creator, which takes it off and shows this text as the reason.
    /// </summary>
    [DataField]
    public LocId? BiotypeLostReason { get; private set; }
}

using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Blood chemistry picked in the creator; null keeps the species' own.</summary>
    [DataField]
    public ProtoId<WGBloodChemistryPrototype>? BloodChemistry { get; set; }

    /// <summary>Copy of this profile with the given blood chemistry.</summary>
    public HumanoidCharacterProfile WithBloodChemistry(ProtoId<WGBloodChemistryPrototype>? chemistry)
    {
        return new(this) { BloodChemistry = chemistry };
    }

    /// <summary>
    /// Whether the character may pick a blood chemistry at all: an organic body, and no trait that needs the species'
    /// own blood.
    /// </summary>
    public bool CanPickBloodChemistry(IPrototypeManager proto)
    {
        if (WGBiotypeGates.Effective(this, proto) != WGBiotype.Organic)
            return false;

        foreach (var id in TraitPreferences)
        {
            if (proto.TryIndex(id, out var trait) && trait.NativeBloodOnly)
                return false;
        }

        return true;
    }

    /// <summary>Drops a pick the species, effective biotype or traits rule out, leaving the species' own.</summary>
    public void EnsureBloodChemistryValid(IPrototypeManager proto)
    {
        BloodChemistry = CanPickBloodChemistry(proto)
            ? WGBloodChemistryRules.Validate(proto, BloodChemistry, Species)
            : null;
    }
}

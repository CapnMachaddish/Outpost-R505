using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.InnateOrgans;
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
    /// Whether the character may pick a blood chemistry at all: an organic body, and no organ that needs the species'
    /// own blood.
    /// </summary>
    public bool CanPickBloodChemistry(IPrototypeManager proto)
    {
        if (WGBiotypeGates.Effective(this, proto) != WGBiotype.Organic)
            return false;

        return OrganLockingBlood(proto) == null;
    }

    /// <summary>The picked organ that needs the species' own blood, if there is one.</summary>
    public WGOrganOptionPrototype? OrganLockingBlood(IPrototypeManager proto)
    {
        foreach (var pick in InnateOrgans)
        {
            if (proto.TryIndex(pick.Option, out var option) && option.NativeBlood != null)
                return option;
        }

        return null;
    }

    /// <summary>Drops a pick the species, effective biotype or organs rule out, leaving the species' own.</summary>
    public void EnsureBloodChemistryValid(IPrototypeManager proto)
    {
        BloodChemistry = CanPickBloodChemistry(proto)
            ? WGBloodChemistryRules.Validate(proto, BloodChemistry, Species)
            : null;
    }
}

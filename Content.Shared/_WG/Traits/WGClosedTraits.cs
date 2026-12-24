using System.Linq;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Traits;

/// <summary>Traits a species was barred from after characters were saved with them.</summary>
public static class WGClosedTraits
{
    /// <summary>Whether the profile has the trait only because it was saved with it before its species, or everyone, was barred from it.</summary>
    public static bool Kept(TraitPrototype trait, HumanoidCharacterProfile profile)
    {
        return profile.TraitPreferences.Contains(trait.ID) &&
               (trait.Retired || trait.SpeciesLostReason != null && trait.SpeciesBlacklist.Contains(profile.Species));
    }

    /// <summary>
    /// Takes the barred traits off a profile a client sent for a slot, unless the character saved there keeps them. In an
    /// empty slot only a copy of a saved character that keeps them may have them.
    /// </summary>
    public static HumanoidCharacterProfile WithoutNew(HumanoidCharacterProfile sent, int slot,
        IReadOnlyDictionary<int, ICharacterProfile> saved, IPrototypeManager protoManager)
    {
        var result = sent;
        foreach (var id in sent.TraitPreferences)
        {
            if (protoManager.TryIndex(id, out var trait) && Kept(trait, sent) && !MayKeep(trait))
                result = result.WithoutTraitPreference(id, protoManager);
        }

        return result;

        bool MayKeep(TraitPrototype trait)
        {
            if (saved.TryGetValue(slot, out var current))
                return current is HumanoidCharacterProfile own && Kept(trait, own);

            return saved.Values.OfType<HumanoidCharacterProfile>().Any(other => Kept(trait, other) &&
                other.Species == sent.Species && other.TraitPreferences.SetEquals(sent.TraitPreferences));
        }
    }

    /// <summary>How many points the profile's traits are over a category's limit, or 0.</summary>
    public static int PointsOver(HumanoidCharacterProfile profile, TraitCategoryPrototype category, IPrototypeManager protoManager)
    {
        if (category.MaxTraitPoints is not { } max)
            return 0;

        var points = 0;
        foreach (var id in profile.TraitPreferences)
        {
            if (protoManager.TryIndex(id, out var trait) && trait.Category?.Id == category.ID)
                points += trait.Cost;
        }

        return Math.Max(0, points - max);
    }
}

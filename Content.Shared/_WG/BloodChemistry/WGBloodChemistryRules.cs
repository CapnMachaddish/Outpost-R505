using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BloodChemistry;

/// <summary>Which blood chemistries a species has and may pick, shared by the editor, profile validation and the server.</summary>
public static class WGBloodChemistryRules
{
    /// <summary>The chemistry listing the species, else the fallback; null when neither exists.</summary>
    public static WGBloodChemistryPrototype? Native(IPrototypeManager proto, ProtoId<SpeciesPrototype> species)
    {
        WGBloodChemistryPrototype? fallback = null;
        foreach (var chemistry in proto.EnumeratePrototypes<WGBloodChemistryPrototype>())
        {
            if (chemistry.Species.Contains(species))
                return chemistry;

            if (chemistry.Fallback)
                fallback = chemistry;
        }

        return fallback;
    }

    /// <summary>
    /// What a character of the species may pick instead of its native chemistry, ordered by ID: pickable, not the
    /// native one and not blacklisting the species. Empty when the native chemistry is locked.
    /// </summary>
    public static List<WGBloodChemistryPrototype> Offered(IPrototypeManager proto, ProtoId<SpeciesPrototype> species)
    {
        var offered = new List<WGBloodChemistryPrototype>();
        var native = Native(proto, species);
        if (native is { Locked: true })
            return offered;

        foreach (var chemistry in proto.EnumeratePrototypes<WGBloodChemistryPrototype>())
        {
            if (chemistry.Pickable && chemistry != native && !chemistry.SpeciesBlacklist.Contains(species))
                offered.Add(chemistry);
        }

        offered.Sort((a, b) => string.CompareOrdinal(a.ID, b.ID));
        return offered;
    }

    /// <summary>The pick if the species is offered it, else null.</summary>
    public static ProtoId<WGBloodChemistryPrototype>? Validate(IPrototypeManager proto,
        ProtoId<WGBloodChemistryPrototype>? pick,
        ProtoId<SpeciesPrototype> species)
    {
        if (pick is not { } id)
            return null;

        foreach (var chemistry in Offered(proto, species))
        {
            if (chemistry.ID == id.Id)
                return pick;
        }

        return null;
    }

    /// <summary>The database value for a pick; null for none.</summary>
    public static string? ToStored(ProtoId<WGBloodChemistryPrototype>? pick)
    {
        return pick is { } id && !string.IsNullOrEmpty(id.Id) ? id.Id : null;
    }

    /// <summary>The pick a database value holds; null or empty is none.</summary>
    public static ProtoId<WGBloodChemistryPrototype>? FromStored(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
            return null;

        return new ProtoId<WGBloodChemistryPrototype>(stored);
    }
}

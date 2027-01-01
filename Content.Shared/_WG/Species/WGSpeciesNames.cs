using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Species;

/// <summary>Names species for people to read, where only the prototype id is at hand, as in station records.</summary>
public static class WGSpeciesNames
{
    /// <summary>The species' localized name, or the text as it is when no species has that id.</summary>
    public static string Display(IPrototypeManager prototypes, string species)
    {
        return prototypes.TryIndex<SpeciesPrototype>(species, out var prototype) ? Loc.GetString(prototype.Name) : species;
    }
}

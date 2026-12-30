using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BloodTrail;

/// <summary>Which bodies leave paw prints when they walk without shoes.</summary>
public static class WGPawPrints
{
    private static readonly HashSet<ProtoId<SpeciesPrototype>> Species = new()
    {
        "Felionoid",
        "Rodentia",
        "Shadekin",
        "Tajaran",
        "Vulpkanin",
        "WGCanine",
    };

    /// <summary>Whether this body's bare feet are paws.</summary>
    public static bool HasPaws(HumanoidAppearanceComponent humanoid)
    {
        return Species.Contains(humanoid.Species);
    }
}

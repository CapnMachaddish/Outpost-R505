using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceShadekin;

/// <summary>The everyday things that keep the light off a Shadekin, by their exact prototype.</summary>
[RegisterComponent]
public sealed partial class WGSunShadeComponent : Component
{
    /// <summary>Hats with a brim wide enough, while they are worn.</summary>
    [DataField]
    public HashSet<EntProtoId> Hats = new()
    {
        "ClothingHeadHatStrawHat",
        "ClothingHeadHatSombrero",
        "ClothingHeadHatWideBrimmed",
        "ClothingHeadHatWideBrimmedWhite",
        "ClothingHeadHatWideBrimmedPurple",
        "ClothingHeadHatWideBrimmedRed",
        "ClothingHeadHatWideBrimmedGreen",
        "ClothingHeadHatWideBrimmedBlue",
        "ClothingHeadHatWideBrimmedYellow",
        "ClothingHeadHatClownSunhat",
        "WGMeridianClothingHeadCostumeRiceHat",
        "WGMeridianClothingHeadCostumeSombreroGreen",
        "WGMeridianClothingHeadCostumeSombreroShamebrero",
        "WGMeridianClothingHeadCowboyNovaCattlemanWide",
        "WGMeridianClothingHeadCowboyNovaWide",
        "WGMeridianClothingHeadCowboyNovaWideFeathered",
        "WGRMCHatBoonie",
        "WGRMCHatBoonieTan",
    };

    /// <summary>Things that shade whoever holds them up.</summary>
    [DataField]
    public HashSet<EntProtoId> Held = new()
    {
        "FlashlightUmbrella",
    };
}

using Content.Shared.Preferences;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BioAugments;

/// <summary>Maps each withdrawable reagent to its server-owned character balance.</summary>
public sealed record WGBankedChemical(string Reagent, LocId Name,
    Func<HumanoidCharacterProfile, int> Balance,
    Func<HumanoidCharacterProfile, int, HumanoidCharacterProfile> WithBalance)
{
    /// <summary>Black goo shares its balance with the mutation editor.</summary>
    public static readonly WGBankedChemical BlackGoo = new("WGBlackGoo", "wg-bio-black-goo",
        profile => profile.BankedGoo, (profile, total) => profile.WithBioAugments(profile.BioAugments, total));

    /// <summary>The ATM offers only chemicals registered here.</summary>
    public static readonly IReadOnlyList<WGBankedChemical> All = new[] { BlackGoo };
}

/// <summary>Request whole units of one banked reagent at a personal ATM.</summary>
[Serializable, NetSerializable]
public sealed class WGWithdrawChemicalMessage(string reagent, int amount) : BoundUserInterfaceMessage
{
    /// <summary>Reagent ID from the chemical bank.</summary>
    public readonly string Reagent = reagent;

    /// <summary>Units to dispense in a single container.</summary>
    public readonly int Amount = amount;
}

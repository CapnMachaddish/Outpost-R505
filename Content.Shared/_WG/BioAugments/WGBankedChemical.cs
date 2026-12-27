using System.Linq;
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

    /// <summary>Ichor drawn from the hearts in the Gut.</summary>
    public static readonly WGBankedChemical Ichor = new("WGProgenitorIchor", "wg-chimera-ichor",
        profile => profile.BankedIchor, (profile, total) => profile.WithBioAugments(profile.BioAugments, ichor: total));

    /// <summary>Compare every server-owned balance when accepting or refreshing a creator save.</summary>
    public static bool SameBalances(HumanoidCharacterProfile first, HumanoidCharacterProfile second) =>
        All.All(c => c.Balance(first) == c.Balance(second));

    /// <summary>The ATM offers only chemicals registered here.</summary>
    public static readonly IReadOnlyList<WGBankedChemical> All = new[] { BlackGoo, Ichor };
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

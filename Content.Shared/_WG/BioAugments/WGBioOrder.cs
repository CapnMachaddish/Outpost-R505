using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.BioAugments;

/// <summary>Price genetic changes against the saved character.</summary>
public sealed record WGBioOrder(WGBioReserve Reserve, int Credits, int GooCost, int IchorCost)
{
    /// <summary>Persistent storage limit per mutagen, independent of serum capacity.</summary>
    public const int BankCapacity = 1000;

    /// <summary>Check the entire order against separate reserves before debiting any of them.</summary>
    public bool CoversChemicals(HumanoidCharacterProfile profile) =>
        GooCost <= profile.BankedGoo && IchorCost <= profile.BankedIchor;

    /// <summary>DNA is independent of the number, position and presence of body parts.</summary>
    public static bool Organic(HumanoidCharacterProfile profile, IPrototypeManager proto) =>
        proto.TryIndex<SpeciesPrototype>(profile.Species, out var species)
        && WGBiotypeRules.Resolve(profile.Biotype, species) == WGBiotype.Organic;

    // OUTPOST R505 - no more biomod incompatibility with cyberware

    /// <summary>Preview a fresh deployment and charge only for newly purchased stages.</summary>
    public static WGBioOrder? Quote(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        var state = WGBioReserve.Read(profile.BioAugments, proto, newRound: true);
        var credits = 0;
        var goo = 0;
        var ichor = 0;
        foreach (var (id, stage) in profile.BioOrder)
        {
            if (!proto.TryIndex<WGBioAugmentPrototype>(id, out var mutation))
                return null;
            var old = state.Stages.GetValueOrDefault(id);
            if (stage == 0 && old > 0)
            {
                state.Stages.Remove(id);
                continue;
            }
            if (stage <= old || stage > 3)
                return null;
            if (old == 0)
                credits += mutation.Fee;
            for (var i = old; i < stage; i++)
            {
                if (mutation.Chimera)
                    ichor += mutation.Costs[i];
                else
                    goo += mutation.Costs[i];
            }
            state.Stages[id] = stage;
        }

        if (state.Stages.Count > 0 && (!Organic(profile, proto)))
            return null;

        if (state.Stages.Count > 0)
            state.Fuel = WGBioReserve.Capacity;
        return new WGBioOrder(state, credits, goo, ichor);
    }
}

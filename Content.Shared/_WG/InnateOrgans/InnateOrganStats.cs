using Content.Shared._WG.Biotype;
using Content.Shared._WG.BodyRig;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>What the organs picked for a character come to, for the list of what its body does in play.</summary>
public static class InnateOrganStats
{
    /// <param name="always">Whether the gas it breathes is listed when no lungs are picked for it.</param>
    public static List<BodyRigStat> Of(HumanoidCharacterProfile profile, IPrototypeManager proto, bool always)
    {
        var stats = new List<BodyRigStat>();
        var breathes = WGBiotypeGates.Effective(profile, proto) == WGBiotype.Organic;
        var picked = InnateOrganRules.Breathes(profile.InnateOrgans, proto) != null;
        if (breathes && (always || picked) && InnateOrganRules.Breathes(profile.Species, profile.InnateOrgans, proto) is { } gas)
        {
            stats.Add(new BodyRigStat(BodyRigStatGroup.Organs, "breathes", BodyRigStatTone.Same, 0,
                Name: Loc.GetString($"wg-organ-breath-{gas.ToString().ToLowerInvariant()}")));
        }

        foreach (var pick in profile.InnateOrgans)
        {
            // These cost nothing and change nothing outside private interactions.
            if (!proto.TryIndex(pick.Option, out var option) || option.Adult)
                continue;

            var tone = option.Cost < 0 ? BodyRigStatTone.Worse : option.Cost > 0 ? BodyRigStatTone.Better : BodyRigStatTone.Same;
            stats.Add(new BodyRigStat(BodyRigStatGroup.Organs, "organ", tone, InnateOrganRules.Cost(option, pick.Host), Name: Loc.GetString(option.Name)));
        }

        return stats;
    }
}

using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.CharacterSlots;

/// <summary>Makes a copy of a character for another slot.</summary>
public static class WGCharacterCopies
{
    /// <summary>
    /// The character under a free name, as a new one: the starting bank balance, no company, nothing kept from its rounds, and none of
    /// its priced augments, which the save would otherwise buy again out of that balance.
    /// </summary>
    public static HumanoidCharacterProfile Copy(HumanoidCharacterProfile original, IReadOnlyCollection<string> taken,
        Func<ProtoId<WGAugmentPrototype>, bool> isFree)
    {
        var copy = original
            .WithName(FreeName(original.Name, taken))
            .WithBankBalance(HumanoidCharacterProfile.DefaultBalance)
            .WithCompany("None")
            .WithPersistentData(new List<string>(), new List<PersistentProfileComponent>(), new List<PersistentProfileItem>())
            .WithAugmentsOf(new HumanoidCharacterProfile())
            .WithAugments(original.Augments.Where(pick => isFree(pick.Value.Augment)).ToDictionary(pick => pick.Key, pick => pick.Value))
            .WithAugmentImplants(original.AugmentImplants.Where(pick => isFree(pick.Augment)))
            .WithAugmentTraitStyles(original.AugmentTraitStyles);

        // The other copies share the loadouts with the original; this one clones every one of them.
        return copy.Loadouts.Values.FirstOrDefault() is { } loadout ? copy.WithLoadout(loadout) : copy;
    }

    /// <summary>
    /// The name with the first free number from 2 after it, cut short if the two are too long together. A copy of a copy
    /// counts on from the first name.
    /// </summary>
    public static string FreeName(string name, IReadOnlyCollection<string> taken)
    {
        var stem = name;
        var space = name.LastIndexOf(' ');
        if (space > 0 && int.TryParse(name[(space + 1)..], out _) && IsTaken(name[..space]))
            stem = name[..space];

        for (var number = 2; ; number++)
        {
            var suffix = $" {number}";
            var room = HumanoidCharacterProfile.MaxNameLength - suffix.Length;
            var free = (stem.Length > room ? stem[..room].TrimEnd() : stem) + suffix;
            if (!IsTaken(free))
                return free;
        }

        bool IsTaken(string wanted)
        {
            return taken.Any(other => string.Equals(other, wanted, StringComparison.OrdinalIgnoreCase));
        }
    }
}

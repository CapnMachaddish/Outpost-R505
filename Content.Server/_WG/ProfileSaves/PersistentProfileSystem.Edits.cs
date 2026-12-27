using System.Linq;
using Content.Shared.Preferences;

namespace Content.Server._Mono.Persistence;

public sealed partial class PersistentProfileSystem
{
    /// <summary>The profile with the items it doesn't have yet, or null if it has them all.</summary>
    private static HumanoidCharacterProfile? WithItems(HumanoidCharacterProfile profile, List<PersistentProfileItem> added)
    {
        var fresh = added.Where(item => profile.Items.All(entry => entry.Data != item.Data)).ToList();
        return fresh.Count == 0 ? null : profile.WithPersistentData(profile.Flags, profile.Components, profile.Items.Concat(fresh).ToList());
    }

    /// <summary>The list without its first entry that matches.</summary>
    private static List<T> Less<T>(IEnumerable<T> list, Predicate<T> match)
    {
        var left = list.ToList();
        if (left.FindIndex(match) is >= 0 and var at)
            left.RemoveAt(at);

        return left;
    }
}

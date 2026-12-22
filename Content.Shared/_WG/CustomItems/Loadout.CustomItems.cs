using Content.Shared._WG.CustomItems;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences.Loadouts;

public sealed partial class Loadout
{
    /// <summary>
    /// Name the player gave the loadout's item, or null. Like the colours, not part of <see cref="Equals(Loadout?)"/>.
    /// </summary>
    [DataField]
    public string? WGCustomName;

    /// <summary>Description the player gave the loadout's item, or null.</summary>
    [DataField]
    public string? WGCustomDescription;
}

public sealed partial class RoleLoadout
{
    /// <summary>Whether two lists of the same loadouts also carry the same names and descriptions.</summary>
    private static bool WGCustomTextEqual(List<Loadout> a, List<Loadout> b)
    {
        for (var i = 0; i < a.Count && i < b.Count; i++)
        {
            if (a[i].WGCustomName != b[i].WGCustomName || a[i].WGCustomDescription != b[i].WGCustomDescription)
                return false;
        }

        return true;
    }

    /// <summary>Cleans every name and description, as a client may send anything, and drops them where no item takes them.</summary>
    private void SanitizeWGCustomText(IPrototypeManager prototypes, IDependencyCollection collection)
    {
        foreach (var loadouts in SelectedLoadouts.Values)
        {
            foreach (var loadout in loadouts)
            {
                if (loadout.WGCustomName == null && loadout.WGCustomDescription == null)
                    continue;

                var takes = prototypes.TryIndex(loadout.Prototype, out var proto)
                            && WGCustomItemRules.ItemOf(proto, prototypes, collection.Resolve<IComponentFactory>()) != null;
                loadout.WGCustomName = takes ? WGCustomItemRules.Clean(loadout.WGCustomName, WGCustomItemRules.MaxNameLength) : null;
                loadout.WGCustomDescription = takes
                    ? WGCustomItemRules.Clean(loadout.WGCustomDescription, WGCustomItemRules.MaxDescriptionLength)
                    : null;
            }
        }
    }

    /// <summary>
    /// Sets the name and description of a selected loadout's item; empty clears one. Replaces the loadout, so copies of
    /// this one keep theirs.
    /// </summary>
    public void SetWGCustomText(
        ProtoId<LoadoutGroupPrototype> group,
        ProtoId<LoadoutPrototype> loadout,
        string? name,
        string? description)
    {
        if (!SelectedLoadouts.TryGetValue(group, out var loadouts))
            return;

        var index = loadouts.FindIndex(l => l.Prototype == loadout);
        if (index < 0)
            return;

        loadouts[index] = new Loadout
        {
            Prototype = loadouts[index].Prototype,
            WGGagsColors = loadouts[index].WGGagsColors,
            WGCustomName = WGCustomItemRules.Clean(name, WGCustomItemRules.MaxNameLength),
            WGCustomDescription = WGCustomItemRules.Clean(description, WGCustomItemRules.MaxDescriptionLength),
        };
    }
}

using System.Linq;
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

    /// <summary>What the player wrote on the items inside the loadout's item, such as the gun in its case, or null for nothing.</summary>
    [DataField]
    public List<WGNestedItemText>? WGNestedText;

    /// <summary>A copy to change, so whoever else holds this loadout keeps it as it is.</summary>
    public Loadout WGCopy()
    {
        return new Loadout
        {
            Prototype = Prototype,
            WGGagsColors = WGGagsColors,
            WGCustomName = WGCustomName,
            WGCustomDescription = WGCustomDescription,
            WGNestedText = WGNestedText?.ToList(),
        };
    }
}

public sealed partial class RoleLoadout
{
    /// <summary>Whether two lists of the same loadouts also carry the same names and descriptions.</summary>
    private static bool WGCustomTextEqual(List<Loadout> a, List<Loadout> b)
    {
        for (var i = 0; i < a.Count && i < b.Count; i++)
        {
            if (a[i].WGCustomName != b[i].WGCustomName
                || a[i].WGCustomDescription != b[i].WGCustomDescription
                || !WGNestedTextEqual(a[i].WGNestedText, b[i].WGNestedText))
                return false;
        }

        return true;
    }

    private static bool WGNestedTextEqual(List<WGNestedItemText>? a, List<WGNestedItemText>? b)
    {
        if (a == null || b == null)
            return (a?.Count ?? 0) == (b?.Count ?? 0);

        return a.Count == b.Count
               && a.Zip(b).All(p => p.First.Item == p.Second.Item
                                    && p.First.Name == p.Second.Name
                                    && p.First.Description == p.Second.Description);
    }

    /// <summary>Cleans every name and description, as a client may send anything, and drops them where no item takes them.</summary>
    private void SanitizeWGCustomText(IPrototypeManager prototypes, IDependencyCollection collection)
    {
        var factory = collection.Resolve<IComponentFactory>();
        foreach (var loadouts in SelectedLoadouts.Values)
        {
            foreach (var loadout in loadouts)
            {
                if (loadout.WGNestedText != null)
                {
                    loadout.WGNestedText = prototypes.TryIndex(loadout.Prototype, out var holder)
                        ? WGCustomItemRules.CleanNested(loadout.WGNestedText, WGCustomItemRules.NestedOf(holder, prototypes, factory))
                        : null;
                }

                if (loadout.WGCustomName == null && loadout.WGCustomDescription == null)
                    continue;

                var takes = prototypes.TryIndex(loadout.Prototype, out var proto)
                            && WGCustomItemRules.ItemOf(proto, prototypes, factory) != null;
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
    /// <param name="nested">The item inside the loadout's item the text is for, or null for the loadout's item itself.</param>
    public void SetWGCustomText(
        ProtoId<LoadoutGroupPrototype> group,
        ProtoId<LoadoutPrototype> loadout,
        string? name,
        string? description,
        EntProtoId? nested = null)
    {
        if (!SelectedLoadouts.TryGetValue(group, out var loadouts))
            return;

        var index = loadouts.FindIndex(l => l.Prototype == loadout);
        if (index < 0)
            return;

        name = WGCustomItemRules.Clean(name, WGCustomItemRules.MaxNameLength);
        description = WGCustomItemRules.Clean(description, WGCustomItemRules.MaxDescriptionLength);
        var changed = loadouts[index].WGCopy();
        if (nested is { } item)
        {
            var texts = changed.WGNestedText ?? new List<WGNestedItemText>();
            texts.RemoveAll(t => t.Item == item);
            if (name != null || description != null)
                texts.Add(new WGNestedItemText { Item = item, Name = name, Description = description });

            changed.WGNestedText = texts.Count == 0 ? null : texts;
        }
        else
        {
            changed.WGCustomName = name;
            changed.WGCustomDescription = description;
        }

        loadouts[index] = changed;
    }
}

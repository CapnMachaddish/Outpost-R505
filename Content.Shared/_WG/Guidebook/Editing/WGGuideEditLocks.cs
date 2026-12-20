using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>
/// The guide entries no one may suggest edits to: lore pages (<c>lore: true</c> and everything under them) and rule
/// pages (<c>ruleEntry</c> and everything under them). Client and server read the same prototypes, so they agree.
/// </summary>
public static class WGGuideEditLocks
{
    /// <summary>Every locked entry ID.</summary>
    public static HashSet<string> Build(IPrototypeManager proto)
    {
        var locked = new HashSet<string>();
        foreach (var entry in proto.EnumeratePrototypes<GuideEntryPrototype>())
        {
            if (entry.Lore || entry.RuleEntry)
                Add(proto, entry.ID, locked);
        }

        return locked;
    }

    private static void Add(IPrototypeManager proto, string id, HashSet<string> locked)
    {
        if (!locked.Add(id) || !proto.TryIndex<GuideEntryPrototype>(id, out var entry))
            return;

        foreach (var child in entry.Children)
        {
            Add(proto, child, locked);
        }
    }
}

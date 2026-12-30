using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.Links;

/// <summary>Which guide entries link to each entry, read from their pages' guidebook links. Lore links are left out.</summary>
public sealed class WGGuideLinkIndex
{
    private static readonly IReadOnlyList<ProtoId<GuideEntryPrototype>> None = new List<ProtoId<GuideEntryPrototype>>();

    private readonly Dictionary<string, List<ProtoId<GuideEntryPrototype>>> _linkedFrom = new();

    /// <summary>Reads every entry's page once. <paramref name="include"/> picks which entries count as linking pages.</summary>
    public WGGuideLinkIndex(IEnumerable<GuideEntry> entries, WGGuidebookPages pages, Func<GuideEntry, bool>? include = null)
    {
        foreach (var entry in entries)
        {
            if (include != null && !include(entry))
                continue;

            var seen = new HashSet<string>();
            foreach (var link in pages.Get(entry).Links)
            {
                if (link.Lore)
                    continue;

                var target = TargetId(link.Target);
                if (target.Length == 0 || target == entry.Id || !seen.Add(target))
                    continue;

                if (!_linkedFrom.TryGetValue(target, out var list))
                {
                    list = new List<ProtoId<GuideEntryPrototype>>();
                    _linkedFrom[target] = list;
                }

                list.Add(new ProtoId<GuideEntryPrototype>(entry.Id));
            }
        }
    }

    /// <summary>The entries whose pages link to this one, each once.</summary>
    public IReadOnlyList<ProtoId<GuideEntryPrototype>> LinkedFrom(ProtoId<GuideEntryPrototype> id)
    {
        return _linkedFrom.TryGetValue(id.Id, out var list) ? list : None;
    }

    /// <summary>The entry part of a link target: <c>EntryId</c> from <c>EntryId#anchor</c>; empty for <c>#anchor</c>.</summary>
    public static string TargetId(string target)
    {
        var mark = target.IndexOf('#');
        return mark < 0 ? target : target.Substring(0, mark);
    }

    /// <summary>The anchor part of a link target, or null when it has none.</summary>
    public static string? TargetAnchor(string target)
    {
        var mark = target.IndexOf('#');
        return mark < 0 ? null : target.Substring(mark + 1);
    }
}

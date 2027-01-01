using System.Linq;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// The contents tree as IDs before any row is built: the roots and each entry's children, in display order. Shapers
/// registered on <see cref="WGGuidebookTree"/> move entries around in it.
/// </summary>
public sealed class WGGuideTreeShape
{
    /// <summary>The entries the tree is built from.</summary>
    public readonly IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> Entries;

    /// <summary>The top-level entries in display order.</summary>
    public readonly List<ProtoId<GuideEntryPrototype>> Roots = new();

    /// <summary>Each entry's children in display order. Entries without children may have no list.</summary>
    public readonly Dictionary<ProtoId<GuideEntryPrototype>, List<ProtoId<GuideEntryPrototype>>> Children = new();

    public WGGuideTreeShape(IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> entries)
    {
        Entries = entries;
    }

    /// <summary>
    /// The stock shape: each entry's own <c>children</c> that are in the set, under the given roots or every entry
    /// nothing lists as a child, sorted by priority then name. A forced root holds every other root after its own children.
    /// </summary>
    public static WGGuideTreeShape FromChildren(
        IReadOnlyDictionary<ProtoId<GuideEntryPrototype>, GuideEntry> entries,
        List<ProtoId<GuideEntryPrototype>>? rootEntries = null,
        ProtoId<GuideEntryPrototype>? forceRoot = null)
    {
        var shape = new WGGuideTreeShape(entries);
        foreach (var (id, entry) in entries)
        {
            var children = entry.Children.Where(entries.ContainsKey).ToList();
            if (children.Count > 0)
                shape.Children[id] = children;
        }

        if (rootEntries == null)
        {
            var listed = entries.Values.SelectMany(e => e.Children).ToHashSet();
            rootEntries = entries.Keys.Where(id => !listed.Contains(id)).ToList();
        }

        var roots = rootEntries
            .Where(entries.ContainsKey)
            .Select(id => entries[id])
            .OrderBy(e => e.Priority)
            .ThenBy(e => Loc.GetString(e.Name))
            .Select(e => new ProtoId<GuideEntryPrototype>(e.Id));

        if (forceRoot is { } forced && entries.ContainsKey(forced))
        {
            shape.Roots.Add(forced);
            var under = shape.ChildList(forced);
            foreach (var root in roots)
            {
                if (root != forced && !under.Contains(root))
                    under.Add(root);
            }
        }
        else
        {
            shape.Roots.AddRange(roots);
        }

        return shape;
    }

    /// <summary>An entry's child list, made empty if it had none.</summary>
    public List<ProtoId<GuideEntryPrototype>> ChildList(ProtoId<GuideEntryPrototype> id)
    {
        if (!Children.TryGetValue(id, out var children))
        {
            children = new List<ProtoId<GuideEntryPrototype>>();
            Children[id] = children;
        }

        return children;
    }

    /// <summary>The first entry that lists this one as a child, if any.</summary>
    public bool TryGetParent(ProtoId<GuideEntryPrototype> id, out ProtoId<GuideEntryPrototype> parent)
    {
        foreach (var (candidate, children) in Children)
        {
            if (!children.Contains(id))
                continue;

            parent = candidate;
            return true;
        }

        parent = default;
        return false;
    }

    /// <summary>
    /// Moves an entry out of every place it sits and under a new parent, or to the roots when the parent is null. A
    /// negative index appends. Returns false, changing nothing, when either entry isn't in the set or the move would
    /// put an entry under itself.
    /// </summary>
    public bool Move(ProtoId<GuideEntryPrototype> id, ProtoId<GuideEntryPrototype>? parent, int index = -1)
    {
        if (!Entries.ContainsKey(id))
            return false;

        if (parent is { } target && (!Entries.ContainsKey(target) || target == id || IsBelow(target, id)))
            return false;

        Roots.Remove(id);
        foreach (var children in Children.Values)
        {
            children.Remove(id);
        }

        var list = parent is { } newParent ? ChildList(newParent) : Roots;
        if (index < 0 || index > list.Count)
            list.Add(id);
        else
            list.Insert(index, id);

        return true;
    }

    /// <summary>Whether an entry sits anywhere below another.</summary>
    public bool IsBelow(ProtoId<GuideEntryPrototype> id, ProtoId<GuideEntryPrototype> ancestor)
    {
        var seen = new HashSet<ProtoId<GuideEntryPrototype>>();
        var stack = new Stack<ProtoId<GuideEntryPrototype>>();
        stack.Push(ancestor);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (!seen.Add(current) || !Children.TryGetValue(current, out var children))
                continue;

            foreach (var child in children)
            {
                if (child == id)
                    return true;

                stack.Push(child);
            }
        }

        return false;
    }
}

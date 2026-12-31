using System.Linq;

namespace Content.Client._WG.ActionOrder;

/// <summary>The order a player keeps their actions in, and the actions they took off the bar.</summary>
public sealed class WGActionLayout
{
    private const char ListSeparator = '|';
    private const char KeySeparator = ',';
    private const char ContainerMark = '@';
    private const char CopyMark = '#';

    private List<string> _order = new();
    private readonly HashSet<string> _removed = new();

    public IReadOnlyList<string> Order => _order;
    public IReadOnlyCollection<string> Removed => _removed;
    public bool IsEmpty => _order.Count == 0 && _removed.Count == 0;

    /// <summary>Names an action by its prototype and that of the item it comes from.</summary>
    public static string Key(string action, string? container)
    {
        return container == null ? action : $"{action}{ContainerMark}{container}";
    }

    /// <summary>Names one of several actions that share a key. The first keeps the key as it is.</summary>
    public static string Copy(string key, int number)
    {
        return number <= 1 ? key : $"{key}{CopyMark}{number}";
    }

    /// <summary>Whether a key is this one, with a number or without.</summary>
    public static bool IsCopyOf(string numbered, string key)
    {
        return numbered == key || numbered.StartsWith($"{key}{CopyMark}", StringComparison.Ordinal);
    }

    /// <summary>Reads a layout saved by <see cref="Format"/>.</summary>
    public static WGActionLayout Parse(string saved)
    {
        var layout = new WGActionLayout();
        var lists = saved.Split(ListSeparator);
        layout._order.AddRange(Keys(lists[0]).Distinct());
        if (lists.Length > 1)
            layout._removed.UnionWith(Keys(lists[1]));

        return layout;
    }

    /// <summary>Writes the order and the removed actions as <c>A,B|C</c>, or nothing for an empty layout.</summary>
    public string Format()
    {
        return IsEmpty
            ? string.Empty
            : $"{string.Join(KeySeparator, _order)}{ListSeparator}{string.Join(KeySeparator, _removed)}";
    }

    /// <summary>Takes over the bar, and the actions missing from it. Any the player doesn't have keep their place.</summary>
    public void Remember(IEnumerable<string> bar, IEnumerable<string> offBar)
    {
        var order = bar.Distinct().ToList();
        var shown = order.ToHashSet();
        var off = offBar.Where(key => !shown.Contains(key)).ToHashSet();

        var next = 0;
        foreach (var key in _order)
        {
            if (shown.Contains(key))
                next = order.IndexOf(key) + 1;
            else if (!off.Contains(key))
                order.Insert(next++, key);
        }

        _order = order;
        _removed.ExceptWith(shown);
        _removed.UnionWith(off);
    }

    /// <summary>The place of an action in the order, or else that of the same action from another item.</summary>
    public int? Rank(string key)
    {
        var exact = _order.IndexOf(key);
        if (exact >= 0)
            return exact;

        var action = ActionOf(key);
        var similar = _order.FindIndex(other => ActionOf(other) == action);
        return similar >= 0 ? similar : null;
    }

    private static string ActionOf(string key)
    {
        return key.Split(ContainerMark, CopyMark)[0];
    }

    private static IEnumerable<string> Keys(string list)
    {
        return list.Split(KeySeparator).Select(key => key.Trim()).Where(key => key.Length > 0);
    }
}

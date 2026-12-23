using System.Linq;

namespace Content.Shared._WG.CharacterSlots;

/// <summary>The player's own order of their character slots, as saved in <see cref="WGCharacterSlotsCVars.Order"/>.</summary>
public static class WGCharacterOrder
{
    /// <summary>Reads a saved order, skipping what isn't a slot and repeats.</summary>
    public static List<int> Parse(string saved)
    {
        var order = new List<int>();
        foreach (var entry in saved.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(entry.Trim(), out var slot) && slot >= 0 && !order.Contains(slot))
                order.Add(slot);
        }

        return order;
    }

    public static string Format(IEnumerable<int> order)
    {
        return string.Join(",", order);
    }

    /// <summary>The slots in the saved order, then the ones it doesn't name, lowest first.</summary>
    public static List<int> Sort(IEnumerable<int> slots, IReadOnlyList<int> order)
    {
        var left = slots.OrderBy(slot => slot).ToList();
        var sorted = order.Where(left.Remove).ToList();
        sorted.AddRange(left);
        return sorted;
    }

    /// <summary>The saved order with the slots it doesn't name after it, lowest first.</summary>
    public static List<int> Complete(IEnumerable<int> slots, IReadOnlyList<int> order)
    {
        var complete = order.ToList();
        complete.AddRange(slots.Where(slot => !order.Contains(slot)).OrderBy(slot => slot));
        return complete;
    }

    /// <summary>
    /// A new saved order with the slots on show as they are now. The old order's other slots, of another server with more
    /// characters, stay in it after them.
    /// </summary>
    public static List<int> Replace(IReadOnlyList<int> order, IReadOnlyList<int> shown)
    {
        var replaced = shown.ToList();
        replaced.AddRange(order.Where(slot => !shown.Contains(slot)));
        return replaced;
    }
}

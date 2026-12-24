using System.Linq;

namespace Content.Server._WG.RaceAvali.PackBraid;

/// <summary>Reads a pack out of its members' names, as in "Ko Aviator Pack".</summary>
public static class WGPackNames
{
    private const string PackWord = "Pack";

    /// <summary>The pack most of these people are named for, the earlier one if two are even, or null if none is.</summary>
    public static string? PackOf(IEnumerable<string> names)
    {
        return names.Select(name => PackOf(name))
            .OfType<string>()
            .GroupBy(pack => pack, StringComparer.OrdinalIgnoreCase)
            .MaxBy(group => group.Count())?
            .Key;
    }

    /// <summary>The pack in one name: all after the first word, if it ends in "Pack" and says which.</summary>
    public static string? PackOf(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 2 && words[^1].Equals(PackWord, StringComparison.OrdinalIgnoreCase)
            ? string.Join(' ', words.Skip(1))
            : null;
    }
}

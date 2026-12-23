using Content.Shared.Verbs;

namespace Content.Shared._WG.VerbHotkeys;

/// <summary>Reads the player's verb slots and finds the verb one names.</summary>
public static class WGVerbHotkeys
{
    /// <summary>Longest verb name a slot holds.</summary>
    public const int MaxNameLength = 64;

    /// <summary>The slots as saved in <see cref="WGVerbHotkeyCVars.Verbs"/>, one entry for each key.</summary>
    public static string[] Parse(string saved)
    {
        var lines = saved.Split('\n');
        var names = new string[WGVerbHotkeyKeys.Slots.Length];
        for (var i = 0; i < names.Length; i++)
        {
            names[i] = i < lines.Length ? lines[i].Trim() : string.Empty;
        }

        return names;
    }

    public static string Format(string[] names)
    {
        return string.Join("\n", names);
    }

    /// <summary>
    /// The verb with this name, in any capitals. When there is none, the first whose name goes on after it, so "Eject"
    /// also finds "Eject magazine".
    /// </summary>
    public static Verb? Find(IEnumerable<Verb> verbs, string name)
    {
        if (name.Length == 0)
            return null;

        Verb? longer = null;
        foreach (var verb in verbs)
        {
            if (string.Equals(verb.Text, name, StringComparison.OrdinalIgnoreCase))
                return verb;

            if (longer == null && verb.Text.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase))
                longer = verb;
        }

        return longer;
    }
}

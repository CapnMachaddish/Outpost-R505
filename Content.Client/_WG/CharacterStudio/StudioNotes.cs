using System.Linq;
using Content.Shared._WG.BodyRig;

namespace Content.Client._WG.CharacterStudio;

/// <summary>A guess of the checklist that the player answered with On Purpose.</summary>
/// <param name="About">What it says, as <see cref="StudioTask.Loc"/> has it.</param>
/// <param name="Owner">The part it is about, by the number that <see cref="StudioDocument"/> gives it, or the body or the character.</param>
/// <param name="Marking">The key of the marking of the character it is about, or 0.</param>
public readonly record struct StudioNote(string About, int Owner, int Facing, BodyRigAnchorSlot? Anchor, int Marking = 0);

/// <summary>
/// What was done on purpose, by body, as it is kept on this computer: a body goes by the start of its hash, and a character's
/// organs by the name of its draft. A body that is saved again is kept under its new hash as well.
/// </summary>
public static class StudioNotes
{
    /// <summary>Most bodies kept; the one longest unchanged makes way.</summary>
    public const int MaxKept = 100;

    private const int KeyLength = 16;
    private const char Between = ';';
    private const char After = '=';
    private const char Notes = ',';

    public static string KeyOf(string hash)
    {
        return hash.Length <= KeyLength ? hash : hash.Substring(0, KeyLength);
    }

    /// <summary>The notes kept under a key.</summary>
    public static List<string> Read(string kept, string key)
    {
        var entry = kept.Split(Between).FirstOrDefault(entry => IsOf(entry, key));
        return entry == null
            ? new List<string>()
            : entry.Substring(key.Length + 1).Split(Notes, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    /// <summary>What to keep with the notes of a key changed to these.</summary>
    public static string Write(string kept, string key, List<string> notes)
    {
        var entries = kept.Split(Between, StringSplitOptions.RemoveEmptyEntries).Where(entry => !IsOf(entry, key)).ToList();
        if (notes.Count > 0)
            entries.Add($"{key}{After}{string.Join(",", notes)}");

        if (entries.Count > MaxKept)
            entries.RemoveRange(0, entries.Count - MaxKept);

        return string.Join(";", entries);
    }

    private static bool IsOf(string entry, string key)
    {
        return entry.Length > key.Length && entry[key.Length] == After && entry.StartsWith(key, StringComparison.Ordinal);
    }
}

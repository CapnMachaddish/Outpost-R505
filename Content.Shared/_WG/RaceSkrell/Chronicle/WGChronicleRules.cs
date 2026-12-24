using System.Text;

namespace Content.Shared._WG.RaceSkrell.Chronicle;

/// <summary>The limits on a chronicle. The two lengths are also the widths of its columns in the database.</summary>
public static class WGChronicleRules
{
    /// <summary>The longest entry, in characters.</summary>
    public const int MaxText = 400;

    /// <summary>How many entries a book holds before the oldest falls out.</summary>
    public const int MaxEntries = 50;

    /// <summary>How many people can sign one entry.</summary>
    public const int MaxSignatures = 10;

    /// <summary>The longest name in a signature, in characters.</summary>
    public const int MaxName = 64;

    /// <summary>
    /// Text cut to <paramref name="max"/> characters, without what a database refuses. Line breaks stay only where
    /// <paramref name="lines"/> allows them.
    /// </summary>
    public static string Clean(string text, int max, bool lines)
    {
        var builder = new StringBuilder();
        foreach (var rune in text.Trim().EnumerateRunes())
        {
            var kept = rune;
            if (Rune.IsControl(rune))
            {
                if (rune.Value != '\n')
                    continue;

                if (!lines)
                    kept = new Rune(' ');
            }

            if (builder.Length + kept.Utf16SequenceLength > max)
                break;

            builder.Append(kept.ToString());
        }

        return builder.ToString().Trim();
    }
}

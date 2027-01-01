namespace Content.Client._WG.Announcements;

/// <summary>Lays out announcement text that is drawn straight to the screen, over the game view.</summary>
public static class WGScreenText
{
    /// <summary>The most of the view's width a line takes, which keeps it clear of the icons at the view's edges.</summary>
    public const float MaxWidthShare = 0.7f;

    /// <summary>
    /// Breaks text into lines no wider than <paramref name="width"/>, at spaces where there are any.
    /// </summary>
    /// <param name="measure">How wide a line is drawn.</param>
    public static List<string> Wrap(string text, float width, Func<string, float> measure)
    {
        var lines = new List<string>();
        var rest = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (rest.Length > 0)
        {
            var fits = 1;
            while (fits < rest.Length && measure(rest[..(fits + 1)]) <= width)
            {
                fits++;
            }

            // Back to the last space, unless one word is wider than the view.
            var cut = fits;
            if (fits < rest.Length && rest.LastIndexOf(' ', fits) is var space && space > 0)
                cut = space;

            lines.Add(rest[..cut].TrimEnd());
            rest = rest[cut..].TrimStart();
        }

        return lines;
    }

    /// <summary>
    /// How much of a text is typed out once it is wrapped anew: as far as the same letter, since only the spaces at the
    /// breaks change, and all of it if all of it was.
    /// </summary>
    public static int Typed(int typed, string before, string after)
    {
        if (typed >= before.Length)
            return after.Length;

        var letters = 0;
        for (var i = 0; i < typed; i++)
        {
            if (before[i] != ' ')
                letters++;
        }

        var end = 0;
        while (letters > 0 && end < after.Length)
        {
            if (after[end++] != ' ')
                letters--;
        }

        return end;
    }

    /// <summary>The left edge of something this wide in the middle of the view, never left of the view itself.</summary>
    public static float Left(UIBox2 view, float width)
    {
        return view.Left + MathF.Max(0f, (view.Width - width) / 2f);
    }
}

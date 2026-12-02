namespace Content.Shared.Chat;

public abstract partial class SharedChatSystem
{
    /// <summary>
    /// The first <paramref name="needle"/> at or after <paramref name="from"/> that isn't escaped with a backslash, so a
    /// tag a player typed (escaped into text) is never taken for the wrap's own. -1 when there is none.
    /// </summary>
    public static int WgIndexOfUnescaped(string text, string needle, int from)
    {
        for (var i = text.IndexOf(needle, from, StringComparison.Ordinal); i >= 0;
             i = text.IndexOf(needle, i + 1, StringComparison.Ordinal))
        {
            // An even run of backslashes before the bracket is escaped backslashes, so the bracket itself is real.
            var slashes = 0;
            for (var j = i - 1; j >= 0 && text[j] == '\\'; j--)
            {
                slashes++;
            }

            if (slashes % 2 == 0)
                return i;
        }

        return -1;
    }
}

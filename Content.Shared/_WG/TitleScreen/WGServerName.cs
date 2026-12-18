namespace Content.Shared._WG.TitleScreen;

/// <summary>Tidies the server name for display.</summary>
public static class WGServerName
{
    /// <summary>The name without its leading hub tags, so "[EN][MRP][18+] Wolfgate" reads "Wolfgate".</summary>
    /// <remarks>A name that is only tags, or has an unclosed one anywhere in them, comes back trimmed but otherwise unchanged.</remarks>
    public static string Clean(string name)
    {
        var start = 0;
        while (true)
        {
            while (start < name.Length && char.IsWhiteSpace(name[start]))
                start++;
            if (start >= name.Length || name[start] != '[')
                break;
            var close = name.IndexOf(']', start);
            if (close < 0)
                return name.Trim();
            start = close + 1;
        }

        var rest = name[start..].Trim();
        return rest.Length > 0 ? rest : name.Trim();
    }

    /// <summary>Whether a cleaned name is Wolfgate's own, which the lobby draws as its pixel wordmark.</summary>
    public static bool IsWolfgate(string name)
    {
        return string.Equals(name.Trim(), "Wolfgate", StringComparison.OrdinalIgnoreCase);
    }
}

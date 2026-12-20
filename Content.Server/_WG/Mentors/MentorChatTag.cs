using Robust.Shared.Player;

namespace Content.Server._WG.Mentors;

/// <summary>Puts the mentor icon before an on-duty mentor's name on OOC and LOOC lines.</summary>
public static class MentorChatTag
{
    /// <summary>The client's <c>MentorIconTag</c> draws this tag.</summary>
    public const string TagName = "wgmentoricon";

    /// <summary>The wrapped line with the tag before the speaker's name, if the speaker is on duty.</summary>
    public static string Apply(WGMentorSystem mentors, ICommonSession player, string name, string wrapped)
    {
        if (!mentors.IsOnDuty(player.UserId))
            return wrapped;

        return Insert(wrapped, name, $"[{TagName}/] ");
    }

    /// <summary>
    /// Inserts a tag before the name in a wrapped chat line. The name is the one right after a markup tag (the wraps
    /// put it in [bold] or [color]), never text inside a tag; a name such as "bold" or "OOC" also appears there or in
    /// the wrap's own words. Unchanged when the name isn't found.
    /// </summary>
    public static string Insert(string wrapped, string name, string tag)
    {
        if (name.Length == 0)
            return wrapped;

        var fallback = -1;
        for (var i = wrapped.IndexOf(name, StringComparison.Ordinal); i >= 0; i = wrapped.IndexOf(name, i + 1, StringComparison.Ordinal))
        {
            if (InsideTag(wrapped, i))
                continue;

            if (i > 0 && wrapped[i - 1] == ']')
                return wrapped.Insert(i, tag);

            if (fallback < 0)
                fallback = i;
        }

        return fallback < 0 ? wrapped : wrapped.Insert(fallback, tag);
    }

    /// <summary>Whether a position is between a markup tag's brackets.</summary>
    private static bool InsideTag(string text, int index)
    {
        return index > 0 && text.LastIndexOf('[', index - 1) > text.LastIndexOf(']', index - 1);
    }
}

namespace Content.Client._WG.Guidebook.Links;

/// <summary>
/// Turns the first mention of another page's title into <c>[textlink="title" link="EntryId"]</c>. Only plain text is
/// touched (see <see cref="WGGuideMarkupScan"/>); the page itself and pages it already links to by hand are skipped.
/// </summary>
public static class WGGuideAutoLinkFilter
{
    /// <summary>
    /// The markup with automatic links added. <paramref name="currentId"/> is the page being shown;
    /// <paramref name="linked"/> holds the entry IDs its writer already linked to.
    /// </summary>
    public static string Apply(string markup, WGGuideAutoLinkTitles titles, string currentId, IEnumerable<string>? linked = null)
    {
        if (titles.Pattern is not { } pattern || markup.Length == 0)
            return markup;

        var used = new HashSet<string>(StringComparer.Ordinal) { currentId };
        if (linked != null)
            used.UnionWith(linked);

        return WGGuideMarkupScan.RewritePlain(markup, plain => pattern.Replace(plain, match =>
        {
            if (!titles.TryGetTarget(match.Value, out var target) || !used.Add(target))
                return match.Value;

            return string.Concat(new[] { "[textlink=\"", match.Value, "\" link=\"", target, "\"]" });
        }));
    }
}

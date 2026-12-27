using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Shared._WG.Guidebook.Markdown;

/// <summary>
/// Reads guide page files as document markup. The path's extension decides the format: a <c>.md</c> page is turned into
/// document markup, any other page is returned as stored.
/// </summary>
public static class WGGuidePageSource
{
    /// <summary>The page file at <paramref name="path"/> as document markup.</summary>
    public static string Read(IResourceManager resources, ResPath path)
    {
        using var reader = resources.ContentFileReadText(path);
        return ToMarkup(reader.ReadToEnd(), path);
    }

    /// <summary>Page text as stored in the file at <paramref name="path"/>, as document markup.</summary>
    public static string ToMarkup(string text, ResPath path)
    {
        return WGGuideMarkdown.IsMarkdownPath(path) ? WGGuideMarkdown.ToDocument(text) : text;
    }
}

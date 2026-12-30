using Content.Client._WG.Guidebook.UI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.Links;

/// <summary>Tooltips for guidebook text links: the target page's title and the start of its text.</summary>
public static class WGGuideLinkPreview
{
    /// <summary>How many characters of the page a preview shows.</summary>
    public const int Length = 200;

    private const float TooltipWidth = 380f;

    /// <summary>
    /// Set as <c>TextLinkTag.WGPreview</c>. Answers only for links inside a <see cref="WGGuidebookWindow"/>; other
    /// windows' links keep no tooltip.
    /// </summary>
    public static Control? Supply(Control sender, string link)
    {
        for (var current = sender.Parent; current != null; current = current.Parent)
        {
            if (current is WGGuidebookWindow window)
                return window.LinkPreview(link);
        }

        return null;
    }

    /// <summary>The first <paramref name="length"/> or so characters of a page's text, cut at a word.</summary>
    public static string Snippet(string plain, int length = Length)
    {
        if (plain.Length <= length)
            return plain;

        var cut = plain.LastIndexOf(' ', length);
        if (cut < length / 2)
            cut = length;

        return string.Concat(plain.Substring(0, cut).TrimEnd(), "...");
    }

    /// <summary>A tooltip with a bold title line over plain text.</summary>
    public static Control MakeTooltip(string title, string text)
    {
        var message = new FormattedMessage();
        message.PushTag(new MarkupNode("bold", null, null));
        message.AddText(title);
        message.Pop();
        if (text.Length > 0)
        {
            message.PushNewline();
            message.AddText(text);
        }

        var tooltip = new Tooltip { MaxWidth = TooltipWidth };
        tooltip.SetMessage(message);
        return tooltip;
    }
}

using System.Diagnostics.CodeAnalysis;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatPortraits;

/// <summary>
/// <c>[wgportrait="HASH"/]</c>: the speaker's headshot at the start of a chat line. The chat box adds it as it draws a
/// line, from the hash the server sent beside the text, so it is never part of the text itself.
/// </summary>
public sealed partial class WGChatPortraitTag : IMarkupTagHandler
{
    public const string TagName = "wgportrait";

    /// <summary>The colour the picture is drawn in while the chat window is faded.</summary>
    private const string TintAttribute = "tint";

    [Dependency] private IEntityManager _entities = default!;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        // The engine asks for a control for the closing node too.
        if (node.Closing
            || !node.Value.TryGetString(out var hash)
            || !_entities.TrySystem<WGChatPortraitSystem>(out var portraits))
            return false;

        var tint = node.Attributes.TryGetValue(TintAttribute, out var faded) && faded.TryGetColor(out var color)
            ? color.Value
            : Color.White;
        control = new WGChatPortrait(portraits, hash, tint);
        return true;
    }

    /// <summary>Puts a headshot on the end of a line that is being built.</summary>
    public static void Add(FormattedMessage line, string hash)
    {
        line.PushTag(new MarkupNode(TagName, new MarkupParameter(hash), null), selfClosing: true);
    }

    /// <summary>The tag with its picture <paramref name="alpha"/> as solid as usual, for the chat window's fade.</summary>
    public static MarkupNode Fade(MarkupNode node, float alpha)
    {
        var attributes = alpha >= 1
            ? null
            : new Dictionary<string, MarkupParameter> { [TintAttribute] = new MarkupParameter(Color.White.WithAlpha(alpha)) };
        return new MarkupNode(TagName, node.Value, attributes);
    }
}

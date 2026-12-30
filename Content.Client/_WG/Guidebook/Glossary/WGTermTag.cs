using System.Diagnostics.CodeAnalysis;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.Glossary;

/// <summary>
/// <c>[wgterm="thalers" key="thaler"/]</c>: a word in a softer colour whose tooltip is its glossary definition. The
/// glossary filter writes these; a key with no term draws the word plainly.
/// </summary>
public sealed class WGTermTag : IMarkupTagHandler
{
    public const string TagName = "wgterm";

    /// <summary>The colour of a marked word.</summary>
    public static readonly Color TermColor = Color.FromHex("#E3CF9A");

    /// <summary>How wide a definition tooltip may grow before it wraps.</summary>
    private const float TooltipWidth = 360f;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var word))
            return false;

        var label = new Label { Text = word };
        if (node.Attributes.TryGetValue("key", out var keyParameter)
            && keyParameter.TryGetString(out var key)
            && WGGlossary.TryGetTerm(key, out var term))
        {
            label.FontColorOverride = TermColor;
            label.MouseFilter = Control.MouseFilterMode.Stop;
            label.TooltipSupplier = _ => Definition(term);
        }

        control = label;
        return true;
    }

    /// <summary>A tooltip with the term's name in bold over its definition.</summary>
    public static Control Definition(WGGlossaryTerm term)
    {
        var message = new FormattedMessage();
        message.PushTag(new MarkupNode("bold", null, null));
        message.AddText(term.Names[0]);
        message.Pop();
        message.PushNewline();
        message.AddText(term.Definition);

        var tooltip = new Tooltip { MaxWidth = TooltipWidth };
        tooltip.SetMessage(message);
        return tooltip;
    }
}

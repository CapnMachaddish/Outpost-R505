using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.FontAwesome;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._WG.Mentors;

/// <summary><c>[wgmentoricon/]</c>: the icon the server puts before an on-duty Mentor's name on OOC and LOOC lines.</summary>
public sealed class MentorIconTag : IMarkupTagHandler
{
    public const string TagName = "wgmentoricon";

    /// <summary>The Font Awesome icon that marks a Mentor in chat.</summary>
    private const string Icon = "graduation-cap";

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        // A self-closing tag is an opening and a closing node, and the engine asks for a control for each.
        if (node.Closing)
            return false;

        var label = WGFontAwesome.Label(Icon, 10);
        label.FontColorOverride = ChatChannelExtensions.MentorColor;
        label.ToolTip = Loc.GetString("wg-mentor-chat-icon-tooltip");
        label.MouseFilter = Control.MouseFilterMode.Stop;
        control = label;
        return true;
    }
}

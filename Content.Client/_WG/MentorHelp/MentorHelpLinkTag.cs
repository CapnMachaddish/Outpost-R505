using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// <c>[wgmentorhelp=12/]</c>: a clickable link in a Mentor Help chat line that opens the window on question 12. Only
/// this client writes it, see <see cref="MentorHelpUIController"/>.
/// </summary>
public sealed partial class MentorHelpLinkTag : IMarkupTagHandler
{
    public const string TagName = "wgmentorhelp";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetLong(out var value) || value is not { } ticket || ticket < 1 || ticket > int.MaxValue)
            return false;

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var label = new Label
        {
            Text = Loc.GetString("wg-mhelp-chat-link"),
            FontColorOverride = skin.AccentDim,
            MouseFilter = Control.MouseFilterMode.Stop,
            DefaultCursorShape = Control.CursorShape.Hand,
        };
        label.OnMouseEntered += _ => label.FontColorOverride = skin.Accent;
        label.OnMouseExited += _ => label.FontColorOverride = skin.AccentDim;
        label.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            _ui.GetUIController<MentorHelpUIController>().OpenTicket((int) ticket);
        };

        control = label;
        return true;
    }
}

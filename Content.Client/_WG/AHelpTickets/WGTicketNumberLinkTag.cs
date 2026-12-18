using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Stylesheets;
using Content.Client.UserInterface.Systems.Bwoink;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.AHelpTickets;

/// <summary>
/// <c>[wgticketnum=12/]</c>: a ticket number typed in admin chat, as a link that opens ticket 12 in the ticket panel,
/// or in Ticket history when it is from an earlier round. Only the server writes it, into admin chat lines.
/// </summary>
public sealed partial class WGTicketNumberLinkTag : IMarkupTagHandler
{
    public const string TagName = "wgticketnum";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetLong(out var value) || value is not { } number || number < 1 || number > int.MaxValue)
            return false;

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var label = new Label
        {
            Text = Loc.GetString("wg-ahelp-tickets-number", ("number", number)),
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
            var controller = _ui.GetUIController<AHelpUIController>();
            controller.EnsureUIHelper();
            if (controller.UIHelper is WGTicketAHelpUIHandler tickets)
                tickets.OpenTicketNumber((int) number);
        };

        control = label;
        return true;
    }
}

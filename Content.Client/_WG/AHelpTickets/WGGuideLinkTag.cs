using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Stylesheets;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Shared._WG.CCVar;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.AHelpTickets;

/// <summary>
/// <c>[wgguide="ID"/]</c>: a link that opens the guidebook on that page. Staff share pages in a ticket with it; the
/// server only ever writes it with an ID it has checked.
/// </summary>
public sealed partial class WGGuideLinkTag : IMarkupTagHandler
{
    public const string TagName = "wgguide";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var id) || !_proto.TryIndex<GuideEntryPrototype>(id, out var guide))
            return false;

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var label = new Label
        {
            Text = Loc.GetString("wg-ahelp-guide-link", ("title", Loc.GetString(guide.Name))),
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
            _ui.GetUIController<GuidebookUIController>().OpenGuidebook(selected: new ProtoId<GuideEntryPrototype>(guide.ID));
        };

        control = label;
        return true;
    }
}

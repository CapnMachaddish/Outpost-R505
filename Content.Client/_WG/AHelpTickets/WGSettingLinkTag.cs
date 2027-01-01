using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.Stylesheets;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Shared._WG.CCVar;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.AHelpTickets;

/// <summary>
/// <c>[wgsetting="KEY"/]</c>: a link that opens the options window on one setting. Staff share settings in a ticket
/// with it; the key names the setting's controls (<see cref="Content.Client._WG.Options.WGOptionsSetting"/>).
/// </summary>
public sealed partial class WGSettingLinkTag : IMarkupTagHandler
{
    public const string TagName = "wgsetting";

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var key))
            return false;

        var options = _ui.GetUIController<OptionsUIController>();

        // A setting since moved or renamed still shows that something was linked.
        if (options.WgFindSetting(key) is not { } setting)
        {
            control = new Label { Text = Loc.GetString("wg-ahelp-setting-link-gone"), StyleClasses = { "LabelSubText" } };
            return true;
        }

        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var label = new Label
        {
            Text = Loc.GetString("wg-ahelp-setting-link", ("label", setting.Label)),
            ToolTip = setting.Path,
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
            options.WgOpenSetting(key);
        };

        control = label;
        return true;
    }
}

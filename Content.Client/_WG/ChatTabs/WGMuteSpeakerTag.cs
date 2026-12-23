using System.Diagnostics.CodeAnalysis;
using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatTabs;

/// <summary>
/// <c>[wgmute="NAME"/]</c>: a button that mutes an automated radio speaker. Added after its lines by
/// <see cref="ChatTabsUIController.AddMuteLink"/>.
/// </summary>
public sealed partial class WGMuteSpeakerTag : IMarkupTagHandler
{
    public const string TagName = "wgmute";

    private static readonly Color Idle = Color.FromHex("#7B7F7E");

    [Dependency] private IUserInterfaceManager _ui = default!;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var name) || name.Length == 0)
            return false;

        var label = WGFontAwesome.Label("volume-xmark", 9);
        label.ToolTip = Loc.GetString("wg-chat-mute-tooltip", ("name", name));
        label.FontColorOverride = Idle;
        label.MouseFilter = Control.MouseFilterMode.Stop;
        label.DefaultCursorShape = Control.CursorShape.Hand;
        label.OnMouseEntered += _ => label.FontColorOverride = Color.White;
        label.OnMouseExited += _ => label.FontColorOverride = Idle;
        label.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            _ui.GetUIController<ChatTabsUIController>().Mute(name);
        };

        control = label;
        return true;
    }
}

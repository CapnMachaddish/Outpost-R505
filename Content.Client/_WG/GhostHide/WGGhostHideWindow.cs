using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.GhostHide;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;

namespace Content.Client._WG.GhostHide;

/// <summary>Says what hiding a player does and that only staff can undo it, takes a line for staff and asks twice.</summary>
public sealed class WGGhostHideWindow : DefaultWindow
{
    private const float Wide = 400;

    private readonly WolfgateSkin _skin;

    /// <summary>The player confirmed, with their line for staff.</summary>
    public event Action<string>? Confirmed;

    /// <summary>The line for staff and the button, for tests.</summary>
    public readonly LineEdit Note;
    public readonly WGWarnButton Confirm;

    public WGGhostHideWindow(string name)
    {
        _skin = WolfgateSkins.Get(IoCManager.Resolve<IConfigurationManager>().GetCVar(WolfgateCVars.UiStyle));
        Title = Loc.GetString("wg-ghost-hide-title");
        SetWidth = Wide;
        MinSize = new Vector2(Wide, 0);
        Resizable = false;

        var column = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 8, Margin = new Thickness(8) };
        Contents.AddChild(column);
        Say(column, Loc.GetString("wg-ghost-hide-what", ("name", name)), _skin.Text);
        Say(column, Loc.GetString("wg-ghost-hide-alive"), _skin.Text);
        Say(column, Loc.GetString("wg-ghost-hide-forever"), _skin.Caution);
        Say(column, Loc.GetString("wg-ghost-hide-private"), _skin.TextMuted);

        Note = new LineEdit
        {
            HorizontalExpand = true,
            PlaceHolder = Loc.GetString("wg-ghost-hide-note"),
            IsValid = text => text.Length <= WGGhostHideRequestEvent.MaxNote,
        };
        column.AddChild(Note);

        var keys = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, HorizontalAlignment = HAlignment.Right };
        column.AddChild(keys);
        var cancel = new Button { Text = Loc.GetString("wg-ghost-hide-cancel") };
        cancel.OnPressed += _ => Close();
        keys.AddChild(cancel);
        Confirm = new WGWarnButton { Text = Loc.GetString("wg-ghost-hide-confirm"), Warning = Loc.GetString("wg-ghost-hide-warning", ("name", name)) };
        Confirm.OnConfirmed += _ =>
        {
            Confirmed?.Invoke(Note.Text);
            Close();
        };
        keys.AddChild(Confirm);
    }

    private static void Say(BoxContainer column, string text, Color color)
    {
        var line = new RichTextLabel { HorizontalExpand = true };
        line.SetMessage(text, color);
        column.AddChild(line);
    }
}

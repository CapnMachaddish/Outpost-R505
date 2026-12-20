using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>A small message window with a confirm button and an optional cancel button: the license agreement and the "sent" notice.</summary>
public sealed class WGGuideEditorDialog : FancyWindow
{
    /// <summary>Raised when the player presses the confirm button, before the window closes.</summary>
    public event Action? Confirmed;

    public WGGuideEditorDialog(string title, string message, string confirm, string? cancel = null)
    {
        Title = title;
        SetSize = new Vector2(420, 220);
        MinSize = new Vector2(320, 160);
        Resizable = true;

        var text = new RichTextLabel { HorizontalExpand = true, VerticalExpand = true, Margin = new Thickness(8) };
        text.SetMessage(FormattedMessage.FromUnformatted(message));

        var confirmButton = new Button { Text = confirm, MinWidth = 80 };
        confirmButton.OnPressed += _ =>
        {
            Confirmed?.Invoke();
            Close();
        };

        var buttons = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Right,
            SeparationOverride = 6,
            Margin = new Thickness(8, 0, 8, 8),
        };

        if (cancel != null)
        {
            var cancelButton = new Button { Text = cancel, MinWidth = 80 };
            cancelButton.OnPressed += _ => Close();
            buttons.AddChild(cancelButton);
        }

        buttons.AddChild(confirmButton);

        ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { text, buttons },
        });
    }
}

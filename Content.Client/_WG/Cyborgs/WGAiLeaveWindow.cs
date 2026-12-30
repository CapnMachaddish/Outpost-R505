using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cyborgs;

/// <summary>Says what leaving an AI core does, with a button that has to be pressed twice.</summary>
public sealed class WGAiLeaveWindow : DefaultWindow
{
    private readonly RichTextLabel _text = new() { MaxWidth = 380 };

    /// <summary>Raised once the player has confirmed.</summary>
    public event Action? OnLeave;

    public readonly WGWarnButton Leave;

    public WGAiLeaveWindow()
    {
        Title = Loc.GetString("wg-ai-core-leave-title");
        MinSize = new Vector2(320, 0);
        Resizable = false;

        Leave = new WGWarnButton
        {
            Text = Loc.GetString("wg-ai-core-leave-accept"),
            Warning = Loc.GetString("wg-ai-core-leave-warning"),
        };
        Leave.OnConfirmed += _ => OnLeave?.Invoke();
        var stay = new Button { Text = Loc.GetString("wg-ai-core-leave-deny") };
        stay.OnPressed += _ => Close();

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 12,
            Margin = new Thickness(6, 4, 6, 6),
            Children =
            {
                _text,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    HorizontalAlignment = HAlignment.Right,
                    SeparationOverride = 12,
                    Children = { stay, Leave },
                },
            },
        });
    }

    public void SetText(string text)
    {
        Leave.Disarm();
        _text.SetMessage(FormattedMessage.FromUnformatted(text));
    }
}

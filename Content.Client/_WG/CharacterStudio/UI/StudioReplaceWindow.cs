using Content.Client._WG.CustomMarkings.UI;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>Asks before another body takes the place of one with unsaved work.</summary>
public sealed class StudioReplaceWindow : CustomMarkingWindow
{
    /// <summary>Open the other body.</summary>
    public event Action? OnReplace;

    public StudioReplaceWindow(string body)
    {
        Title = Loc.GetString("wg-character-studio-replace-title");
        Resizable = false;

        var replace = new Button { Text = Loc.GetString("wg-character-studio-replace-open"), StyleClasses = { "Caution" } };
        replace.OnPressed += _ =>
        {
            Close();
            OnReplace?.Invoke();
        };
        var keep = new Button { Text = Loc.GetString("wg-custom-marking-close-keep") };
        keep.OnPressed += _ => Close();

        Contents.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 12,
            Margin = new Thickness(8),
            Children =
            {
                new Label { Text = Loc.GetString("wg-character-studio-replace-text", ("name", body)) },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 8,
                    HorizontalAlignment = HAlignment.Right,
                    Children = { keep, replace },
                },
            },
        });
    }
}
